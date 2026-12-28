using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// Shows land in 3D: a height map with a ground picture laid over it.
///
/// Orbiting, dragging with the left button turns round the land, dragging with the right or middle button (or with Shift
/// held) moves over it, and the wheel zooms. Walking, dragging looks around, W A S D or the arrow keys walk and Shift
/// walks faster. The view takes the keyboard when it's clicked.
///
/// It draws and walks on a thread of its own, and only when something has changed, so a view left open costs nothing.
/// </summary>
public sealed partial class TerrainView
{
    #region Constants

    private const float DegreesPerPixel = 0.3f;
    private const float LookDegreesPerPixel = 0.2f;
    private const float WheelNotch = 120;
    private const float FastWalk = 3;

    #endregion

    #region Fields

    // held while the camera, the keys or the look are used: the page changes them and the drawing thread reads them
    private readonly Lock _gate = new();
    private readonly HashSet<VirtualKey> _keys = [];
    private Look _look = new(0, 0, 96, null, null, 0, 1, Vector4.One, 0);

    // draws the view while it's shown
    private TerrainPainter? _painter;

    private Point? _dragFrom;
    private bool _panning;

    #endregion

    #region Structures

    // the properties as the drawing thread sees them, which can't read them itself
    private sealed record Look(float Width, float Height, float Dpi, TerrainHeights? Heights, TerrainImage? Ground, float TileSize, float Shading,
        Vector4 Sky, float WalkSpeed);

    #endregion

    #region Constructors

    public TerrainView()
    {
        InitializeComponent();
        Camera.EyeHeight = (float) EyeHeight;
        ApplyLook();

        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += (_, _) => _dragFrom = null;
        PointerWheelChanged += OnWheel;
        KeyDown += OnKeyDown;
        KeyUp += (_, e) => ReleaseKey(e.Key);
        LostFocus += (_, _) => ReleaseKeys();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        Surface.SizeChanged += (_, _) => ApplyLook();
        Surface.CompositionScaleChanged += (_, _) => ApplyLook();
    }

    #endregion

    #region Properties

    public static readonly DependencyProperty HeightsProperty = DependencyProperty.Register(
        nameof(Heights), typeof(TerrainHeights), typeof(TerrainView), new PropertyMetadata(null, OnHeightsChanged));

    // the shape of the land. New heights over the same area keep the camera where it is
    public TerrainHeights? Heights
    {
        get => (TerrainHeights?) GetValue(HeightsProperty);
        set => SetValue(HeightsProperty, value);
    }

    public static readonly DependencyProperty GroundProperty = DependencyProperty.Register(
        nameof(Ground), typeof(TerrainImage), typeof(TerrainView), new PropertyMetadata(null, OnLookChanged));

    // the picture on the ground, laid on from straight above. None leaves it white
    public TerrainImage? Ground
    {
        get => (TerrainImage?) GetValue(GroundProperty);
        set => SetValue(GroundProperty, value);
    }

    public static readonly DependencyProperty GroundTileSizeProperty = DependencyProperty.Register(
        nameof(GroundTileSize), typeof(double), typeof(TerrainView), new PropertyMetadata(0.0, OnLookChanged));

    // how many map pixels one copy of the ground picture covers before it repeats, or 0 for one copy over all the land
    public double GroundTileSize
    {
        get => (double) GetValue(GroundTileSizeProperty);
        set => SetValue(GroundTileSizeProperty, value);
    }

    public static readonly DependencyProperty ShadingProperty = DependencyProperty.Register(
        nameof(Shading), typeof(double), typeof(TerrainView), new PropertyMetadata(1.0, OnLookChanged));

    // how much slopes are lit and shaded, 0 (not at all) to 1. Level ground always shows the picture as it is
    public double Shading
    {
        get => (double) GetValue(ShadingProperty);
        set => SetValue(ShadingProperty, value);
    }

    public static readonly DependencyProperty SkyColorProperty = DependencyProperty.Register(
        nameof(SkyColor), typeof(Color), typeof(TerrainView), new PropertyMetadata(Colors.LightSkyBlue, OnLookChanged));

    public Color SkyColor
    {
        get => (Color) GetValue(SkyColorProperty);
        set => SetValue(SkyColorProperty, value);
    }

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(TerrainViewMode), typeof(TerrainView), new PropertyMetadata(TerrainViewMode.Orbit, OnModeChanged));

    public TerrainViewMode Mode
    {
        get => (TerrainViewMode) GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    public static readonly DependencyProperty EyeHeightProperty = DependencyProperty.Register(
        nameof(EyeHeight), typeof(double), typeof(TerrainView), new PropertyMetadata(80.0, OnEyeHeightChanged));

    // how far the eyes are above the ground when walking, in map pixels
    public double EyeHeight
    {
        get => (double) GetValue(EyeHeightProperty);
        set => SetValue(EyeHeightProperty, value);
    }

    public static readonly DependencyProperty WalkSpeedProperty = DependencyProperty.Register(
        nameof(WalkSpeed), typeof(double), typeof(TerrainView), new PropertyMetadata(200.0, OnLookChanged));

    // map pixels a second
    public double WalkSpeed
    {
        get => (double) GetValue(WalkSpeedProperty);
        set => SetValue(WalkSpeedProperty, value);
    }

    // where the view is looking from. Call Redraw after changing it
    public TerrainCamera Camera { get; } = new();

    #endregion

    #region Methods

    // looks at the whole of the land again
    public void ResetCamera()
    {
        lock (_gate)
        {
            Camera.Reset();
        }

        Redraw();
    }

    public void Redraw() => _painter?.Wake();

    private void ApplyLook()
    {
        var look = new Look((float) Surface.ActualWidth, (float) Surface.ActualHeight, 96 * Surface.CompositionScaleX, Heights, Ground, (float) GroundTileSize,
            Math.Clamp((float) Shading, 0, 1), new Vector4(SkyColor.R, SkyColor.G, SkyColor.B, 255) / 255, (float) WalkSpeed);
        lock (_gate)
        {
            _look = look;
        }

        Redraw();
    }

    private static void OnLookChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((TerrainView) d).ApplyLook();

    private static void OnHeightsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (TerrainView) d;
        lock (view._gate)
        {
            view.Camera.SetHeights((TerrainHeights?) e.NewValue);
        }

        view.ApplyLook();
    }

    private static void OnModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (TerrainView) d;
        lock (view._gate)
        {
            view._keys.Clear();
            view.Camera.SetMode((TerrainViewMode) e.NewValue);
        }

        view.Redraw();
    }

    private static void OnEyeHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (TerrainView) d;
        lock (view._gate)
        {
            view.Camera.EyeHeight = Math.Max(1, (float) view.EyeHeight);
        }

        view.Redraw();
    }

    #endregion

    #region Drawing

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyLook();
        _painter?.Stop();
        _painter = new TerrainPainter(Move, NextFrame, Show);
        _painter.Start();
    }

    // the graphics memory is given back while the view isn't shown (another tab), and made again when it is
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ReleaseKeys();
        _dragFrom = null;
        Surface.SwapChain = null;
        _painter?.Stop();
        _painter = null;
    }

    // on the drawing thread
    private TerrainFrame? NextFrame()
    {
        lock (_gate)
        {
            var look = _look;
            if (look.Width < 1 || look.Height < 1) return null;

            return new TerrainFrame(look.Width, look.Height, look.Dpi, look.Heights, look.Ground, look.TileSize, look.Shading, look.Sky,
                Camera.ViewProjection(look.Width / look.Height));
        }
    }

    // on the drawing thread: the page puts the swap chain up when it gets to it, unless the view has gone since
    private void Show(TerrainPainter painter, CanvasSwapChain swapChain) => DispatcherQueue.TryEnqueue(() =>
    {
        if (ReferenceEquals(painter, _painter)) Surface.SwapChain = swapChain;
    });

    #endregion

    #region Moving

    // on the drawing thread: a walk, and the camera's height catching up with the ground. True while there's more to come
    private bool Move(float seconds)
    {
        lock (_gate)
        {
            var walking = Walk(seconds);
            var catchingUp = Camera.CatchUp(seconds);
            return walking || catchingUp;
        }
    }

    // one frame's steps for the keys held down. False when there are none
    private bool Walk(float seconds)
    {
        if (Camera.Mode is not TerrainViewMode.Walk) return false;

        var way = new Vector2(
            Held(VirtualKey.D, VirtualKey.Right) - Held(VirtualKey.A, VirtualKey.Left),
            Held(VirtualKey.W, VirtualKey.Up) - Held(VirtualKey.S, VirtualKey.Down));
        if (way == Vector2.Zero) return false;

        way = Vector2.Normalize(way) * _look.WalkSpeed * seconds * (_keys.Contains(VirtualKey.Shift) ? FastWalk : 1);
        Camera.Step(way.X, way.Y);
        return true;
    }

    private int Held(VirtualKey key, VirtualKey other) => _keys.Contains(key) || _keys.Contains(other) ? 1 : 0;

    private void HoldKey(VirtualKey key)
    {
        lock (_gate)
        {
            _keys.Add(key);
        }
    }

    private void ReleaseKey(VirtualKey key)
    {
        lock (_gate)
        {
            _keys.Remove(key);
        }
    }

    private void ReleaseKeys()
    {
        lock (_gate)
        {
            _keys.Clear();
        }
    }

    #endregion

    #region Input

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        Focus(FocusState.Pointer);
        var point = e.GetCurrentPoint(this);
        _panning = !point.Properties.IsLeftButtonPressed || e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
        if (CapturePointer(e.Pointer)) _dragFrom = point.Position;
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragFrom is not { } from) return;

        var to = e.GetCurrentPoint(this).Position;
        var (right, down) = ((float) (to.X - from.X), (float) (to.Y - from.Y));
        _dragFrom = to;

        lock (_gate)
        {
            if (Mode is TerrainViewMode.Walk)
            {
                Camera.Yaw += right * LookDegreesPerPixel;
                Camera.Pitch += down * LookDegreesPerPixel;
            }
            else if (_panning)
            {
                Camera.Pan(right, down, (float) ActualHeight);
            }
            else
            {
                // the land follows the pointer
                Camera.Yaw -= right * DegreesPerPixel;
                Camera.Pitch += down * DegreesPerPixel;
            }
        }

        Redraw();
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _dragFrom = null;
        ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        if (Mode is not TerrainViewMode.Orbit) return;

        lock (_gate)
        {
            Camera.Zoom(e.GetCurrentPoint(this).Properties.MouseWheelDelta / WheelNotch);
        }

        Redraw();
        e.Handled = true;
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Mode is not TerrainViewMode.Walk) return;

        if (e.Key is VirtualKey.Shift)
        {
            HoldKey(e.Key);
            return;
        }

        if (e.Key is not (VirtualKey.W or VirtualKey.A or VirtualKey.S or VirtualKey.D
            or VirtualKey.Up or VirtualKey.Left or VirtualKey.Down or VirtualKey.Right)) return;

        // Ctrl+S and the like belong to the app
        if (InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) return;

        HoldKey(e.Key);
        Redraw();
        e.Handled = true;
    }

    #endregion
}
