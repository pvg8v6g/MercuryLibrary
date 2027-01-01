using System.Numerics;
using System.Windows.Input;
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
/// walks faster. The view takes the keyboard when it's clicked. The game's view moves and zooms but doesn't turn.
///
/// With a <see cref="BrushSize"/> the left button paints instead: the ground under the pointer is told to
/// <see cref="BrushCommand"/>, and the right button turns or looks, with Shift held moves.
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

    // map pixels the view moves before the page is told
    private const float SpotStep = 128;

    #endregion

    #region Fields

    // held while the camera, the keys or the look are used: the page changes them and the drawing thread reads them
    private readonly Lock _gate = new();
    private readonly HashSet<VirtualKey> _keys = [];
    private Look _look = new(0, 0, 96, null, null, 0, 1, Vector4.One, 0, null, 0, false, null, null);

    // draws the view while it's shown
    private TerrainPainter? _painter;

    private Point? _dragFrom;
    private bool _panning;

    // where the brush is on the land, null when it isn't on any
    private Vector3? _brushAt;

    // where the page was last told the view is looking
    private Vector2 _toldSpot = new(float.NaN);

    // the land as it was when the stroke started. The stroke goes by it to its end: ground rising under the brush would
    // otherwise push the brush along
    private TerrainHeights? _stroke;

    #endregion

    #region Structures

    // the properties as the drawing thread sees them, which can't read them itself
    private sealed record Look(float Width, float Height, float Dpi, TerrainHeights? Heights, TerrainImage? Ground, float TileSize, float Shading,
        Vector4 Sky, float WalkSpeed, TerrainImage? Overlay, float BrushSize, bool Tilted, RockSurface? Rock, GroundDetail? Detail);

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
        PointerCaptureLost += (_, _) =>
        {
            _dragFrom = null;
            EndStroke();
        };
        PointerExited += (_, _) =>
        {
            if (_stroke is null) MoveBrush(null);
        };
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

    public static readonly DependencyProperty StartProperty = DependencyProperty.Register(
        nameof(Start), typeof(TerrainStart), typeof(TerrainView), new PropertyMetadata(null));

    // where to look first at Heights of another size than before, none for the whole of the land. Set it before them: it
    // doesn't move the camera by itself
    public TerrainStart? Start
    {
        get => (TerrainStart?) GetValue(StartProperty);
        set => SetValue(StartProperty, value);
    }

    public static readonly DependencyProperty GroundProperty = DependencyProperty.Register(
        nameof(Ground), typeof(TerrainImage), typeof(TerrainView), new PropertyMetadata(null, OnLookChanged));

    // the picture on the ground, laid on from straight above unless IsGroundTilted. None leaves it white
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

    public static readonly DependencyProperty IsGroundTiltedProperty = DependencyProperty.Register(
        nameof(IsGroundTilted), typeof(bool), typeof(TerrainView), new PropertyMetadata(false, OnLookChanged));

    // the ground picture is the map as its tilted camera draws it (see TerrainHeights.FromTiltedMap), not from straight above:
    // high ground lies further up it. The game's view then shows the picture itself, pixel for pixel
    public bool IsGroundTilted
    {
        get => (bool) GetValue(IsGroundTiltedProperty);
        set => SetValue(IsGroundTiltedProperty, value);
    }

    public static readonly DependencyProperty DetailProperty = DependencyProperty.Register(
        nameof(Detail), typeof(GroundDetail), typeof(TerrainView), new PropertyMetadata(null, OnLookChanged));

    // a sharper picture of the ground where the view is looking, for land too big for one
    public GroundDetail? Detail
    {
        get => (GroundDetail?) GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }

    public static readonly DependencyProperty SpotCommandProperty = DependencyProperty.Register(
        nameof(SpotCommand), typeof(ICommand), typeof(TerrainView), new PropertyMetadata(null));

    // told where on the map the view is looking, or walking, as a Point in map pixels, whenever that has moved a little way
    public ICommand? SpotCommand
    {
        get => (ICommand?) GetValue(SpotCommandProperty);
        set => SetValue(SpotCommandProperty, value);
    }

    public static readonly DependencyProperty RockProperty = DependencyProperty.Register(
        nameof(Rock), typeof(RockSurface), typeof(TerrainView), new PropertyMetadata(null, OnLookChanged));

    // the rock on the steep faces, none for only the ground picture
    public RockSurface? Rock
    {
        get => (RockSurface?) GetValue(RockProperty);
        set => SetValue(RockProperty, value);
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

    public static readonly DependencyProperty OverlayProperty = DependencyProperty.Register(
        nameof(Overlay), typeof(TerrainImage), typeof(TerrainView), new PropertyMetadata(null, OnLookChanged));

    // a picture laid over the ground's own by its transparency, one copy over all the land
    public TerrainImage? Overlay
    {
        get => (TerrainImage?) GetValue(OverlayProperty);
        set => SetValue(OverlayProperty, value);
    }

    public static readonly DependencyProperty BrushSizeProperty = DependencyProperty.Register(
        nameof(BrushSize), typeof(double), typeof(TerrainView), new PropertyMetadata(0.0, OnLookChanged));

    // how many map pixels the brush is across, or 0 for no brush
    public double BrushSize
    {
        get => (double) GetValue(BrushSizeProperty);
        set => SetValue(BrushSizeProperty, value);
    }

    public static readonly DependencyProperty BrushCommandProperty = DependencyProperty.Register(
        nameof(BrushCommand), typeof(ICommand), typeof(TerrainView), new PropertyMetadata(null));

    // told what the brush does, with a TerrainBrushPoint
    public ICommand? BrushCommand
    {
        get => (ICommand?) GetValue(BrushCommandProperty);
        set => SetValue(BrushCommandProperty, value);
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
            Math.Clamp((float) Shading, 0, 1), new Vector4(SkyColor.R, SkyColor.G, SkyColor.B, 255) / 255, (float) WalkSpeed, Overlay, (float) Math.Max(0, BrushSize),
            IsGroundTilted, Rock, Detail);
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
            view.Camera.SetHeights((TerrainHeights?) e.NewValue, view.Start);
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
        EndStroke();
        _brushAt = null;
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

            TellSpot();

            return new TerrainFrame(look.Width, look.Height, look.Dpi, look.Heights, look.Ground, look.TileSize, look.Shading, look.Sky,
                Camera.ViewProjection(look.Width, look.Height, look.Dpi / 96), look.Overlay, _brushAt is { } at ? new Vector3(at.X, at.Z, look.BrushSize / 2) : Vector3.Zero,
                look.Tilted, look.Rock, look.Detail, Camera.Mode is not TerrainViewMode.Game);
        }
    }

    // on the drawing thread, inside the gate
    private void TellSpot()
    {
        var spot = new Vector2(Camera.Spot.X, Camera.Spot.Z / (_look.Heights?.Stretch ?? 1));
        if (Vector2.Distance(spot, _toldSpot) < SpotStep) return;

        _toldSpot = spot;
        DispatcherQueue.TryEnqueue(() =>
        {
            var point = new Point(spot.X, spot.Y);
            if (SpotCommand is { } command && command.CanExecute(point)) command.Execute(point);
        });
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

            // the camera stays put while the ground under it is painted
            var catchingUp = _stroke is null && Camera.CatchUp(seconds);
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
        e.Handled = true;
        if (BrushSize > 0 && point.Properties.IsLeftButtonPressed)
        {
            StartStroke(e, point.Position);
            return;
        }

        _panning = Mode is TerrainViewMode.Game || point.Properties.IsMiddleButtonPressed || (BrushSize <= 0 && !point.Properties.IsLeftButtonPressed) || e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift);
        if (CapturePointer(e.Pointer)) _dragFrom = point.Position;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var to = e.GetCurrentPoint(this).Position;
        if (_dragFrom is not { } from)
        {
            if (BrushSize <= 0) return;

            MoveBrush(to);
            e.Handled = true;
            return;
        }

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
                Camera.Yaw += right * DegreesPerPixel;
                Camera.Pitch += down * DegreesPerPixel;
            }
        }

        Redraw();
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _dragFrom = null;
        EndStroke();
        ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private void OnWheel(object sender, PointerRoutedEventArgs e)
    {
        if (Mode is TerrainViewMode.Walk) return;

        lock (_gate)
        {
            Camera.Zoom(e.GetCurrentPoint(this).Properties.MouseWheelDelta / WheelNotch);
        }

        Redraw();
        e.Handled = true;
    }

    private void StartStroke(PointerRoutedEventArgs e, Point position)
    {
        MoveBrush(position);
        if (_brushAt is null || Heights is not { } heights || !CapturePointer(e.Pointer)) return;

        _stroke = heights;
        Tell(TerrainBrushAction.Pressed);
    }

    private void EndStroke()
    {
        if (_stroke is null) return;

        lock (_gate)
        {
            _stroke = null;
        }

        Tell(TerrainBrushAction.Released);
        Redraw();
    }

    // the brush goes to the ground under a spot of the view. Null when the pointer left it
    private void MoveBrush(Point? position)
    {
        lock (_gate)
        {
            _brushAt = position is { } spot && (_stroke ?? Heights) is { } heights
                ? Camera.Pick((float) spot.X, (float) spot.Y, (float) ActualWidth, (float) ActualHeight, _look.Dpi / 96, heights)
                : null;
        }

        Tell(TerrainBrushAction.Moved);
        Redraw();
    }

    private void Tell(TerrainBrushAction action)
    {
        var at = _brushAt ?? Vector3.Zero;
        var point = new TerrainBrushPoint(action, at.X, at.Z / (Heights?.Stretch ?? 1), _brushAt is not null);
        if (BrushCommand is { } command && command.CanExecute(point)) command.Execute(point);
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
