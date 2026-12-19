using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Numerics;
using Windows.Foundation;
using MercuryLibrary.Attributes;
using MercuryLibrary.Effekseer;
using MercuryLibrary.Extensions;
using MercuryLibrary.ImageComponents;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Windows.Graphics.DirectX;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace MercuryLibrary.CanvasComponents;

public sealed partial class GameCanvasView
{
    public static readonly DependencyProperty UpdateRateProperty = DependencyProperty.Register(
        nameof(UpdateRate),
        typeof(double),
        typeof(GameCanvasView),
        new PropertyMetadata(16.66666667, OnTargetFpsChanged));

    public double UpdateRate
    {
        get => (double) GetValue(UpdateRateProperty);
        set => SetValue(UpdateRateProperty, value);
    }

    public static readonly DependencyProperty SpritesProperty = DependencyProperty.Register(
        nameof(Sprites),
        typeof(ObservableCollection<PictureBox>),
        typeof(GameCanvasView),
        new PropertyMetadata(null, OnSpritesChanged));

    public ObservableCollection<PictureBox> Sprites
    {
        get => (ObservableCollection<PictureBox>) GetValue(SpritesProperty);
        set => SetValue(SpritesProperty, value);
    }

    public static readonly DependencyProperty UpdateCallbackProperty = DependencyProperty.Register(
        nameof(UpdateCallback),
        typeof(Action<ICanvasAnimatedControl, CanvasAnimatedUpdateEventArgs>),
        typeof(GameCanvasView),
        new PropertyMetadata(null, OnUpdateCallbackChanged));

    private Action<ICanvasAnimatedControl, CanvasAnimatedUpdateEventArgs>? _cachedCallback;

    private static void OnUpdateCallbackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (GameCanvasView) d;
        view._cachedCallback = e.NewValue as Action<ICanvasAnimatedControl, CanvasAnimatedUpdateEventArgs>;
    }

    public Action<ICanvasAnimatedControl, CanvasAnimatedUpdateEventArgs>? UpdateCallback
    {
        get => (Action<ICanvasAnimatedControl, CanvasAnimatedUpdateEventArgs>?) GetValue(UpdateCallbackProperty);
        set => SetValue(UpdateCallbackProperty, value);
    }

    public static readonly DependencyProperty ShowFpsProperty = DependencyProperty.Register(
        nameof(ShowFps),
        typeof(bool),
        typeof(GameCanvasView),
        new PropertyMetadata(false, OnShowFpsChanged));

    private bool _cachedShowFps;

    private static void OnShowFpsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GameCanvasView) d)._cachedShowFps = (bool) e.NewValue;
    }

    public bool ShowFps
    {
        get => (bool) GetValue(ShowFpsProperty);
        set => SetValue(ShowFpsProperty, value);
    }

    public static readonly DependencyProperty ClearColorProperty = DependencyProperty.Register(
        nameof(ClearColor),
        typeof(Color),
        typeof(GameCanvasView),
        new PropertyMetadata(Colors.Black, OnClearColorChanged));

    private Color _cachedClearColor = Colors.Black;

    private static void OnClearColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (GameCanvasView) d;
        var color = (Color) e.NewValue;
        view._cachedClearColor = color;
        view.InternalCanvas.ClearColor = color;
    }

    public Color ClearColor
    {
        get => (Color) GetValue(ClearColorProperty);
        set => SetValue(ClearColorProperty, value);
    }

    public static readonly DependencyProperty AnchorRectProperty = DependencyProperty.Register(
        nameof(AnchorRect),
        typeof(Rect),
        typeof(GameCanvasView),
        new PropertyMetadata(default(Rect), OnAnchorRectChanged));

    private Rect _cachedAnchorRect;

    private static void OnAnchorRectChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GameCanvasView) d)._cachedAnchorRect = (Rect) e.NewValue;
    }

    public Rect AnchorRect
    {
        get => (Rect) GetValue(AnchorRectProperty);
        set => SetValue(AnchorRectProperty, value);
    }

    public static readonly DependencyProperty AnchorColorProperty = DependencyProperty.Register(
        nameof(AnchorColor),
        typeof(Color),
        typeof(GameCanvasView),
        new PropertyMetadata(Colors.Transparent, OnAnchorColorChanged));

    private Color _cachedAnchorColor = Colors.Transparent;

    private static void OnAnchorColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GameCanvasView) d)._cachedAnchorColor = (Color) e.NewValue;
    }

    public Color AnchorColor
    {
        get => (Color) GetValue(AnchorColorProperty);
        set => SetValue(AnchorColorProperty, value);
    }

    public static readonly DependencyProperty SelectionRectProperty = DependencyProperty.Register(
        nameof(SelectionRect),
        typeof(Rect),
        typeof(GameCanvasView),
        new PropertyMetadata(default(Rect), OnSelectionRectChanged));

    private Rect _cachedSelectionRect;

    private static void OnSelectionRectChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GameCanvasView) d)._cachedSelectionRect = (Rect) e.NewValue;
    }

    public Rect SelectionRect
    {
        get => (Rect) GetValue(SelectionRectProperty);
        set => SetValue(SelectionRectProperty, value);
    }

    public static readonly DependencyProperty SelectionColorProperty = DependencyProperty.Register(
        nameof(SelectionColor),
        typeof(Color),
        typeof(GameCanvasView),
        new PropertyMetadata(Colors.Transparent, OnSelectionColorChanged));

    private Color _cachedSelectionColor = Colors.Transparent;

    private static void OnSelectionColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GameCanvasView) d)._cachedSelectionColor = (Color) e.NewValue;
    }

    public Color SelectionColor
    {
        get => (Color) GetValue(SelectionColorProperty);
        set => SetValue(SelectionColorProperty, value);
    }

    public static readonly DependencyProperty SelectionThicknessProperty = DependencyProperty.Register(
        nameof(SelectionThickness),
        typeof(double),
        typeof(GameCanvasView),
        new PropertyMetadata(2.0, OnSelectionThicknessChanged));

    private float _cachedSelectionThickness = 2.0f;

    private static void OnSelectionThicknessChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GameCanvasView) d)._cachedSelectionThickness = (float) (double) e.NewValue;
    }

    public double SelectionThickness
    {
        get => (double) GetValue(SelectionThicknessProperty);
        set => SetValue(SelectionThicknessProperty, value);
    }

    /// <summary>
    /// The DPI every image is loaded at. 0 (the default) uses the DPI saved in each image file.
    /// Win2D sizes an image by its DPI (a 72 DPI image is drawn 96 / 72 = 1.33x bigger), so pixel art saved at
    /// different DPIs comes out at different sizes. Setting 96 draws every image one image pixel per pixel.
    /// </summary>
    public static readonly DependencyProperty ImageDpiProperty = DependencyProperty.Register(
        nameof(ImageDpi),
        typeof(int),
        typeof(GameCanvasView),
        new PropertyMetadata(0, OnImageDpiChanged));

    private int _cachedImageDpi;

    private static void OnImageDpiChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (GameCanvasView) d;
        view._cachedImageDpi = Math.Max(0, (int) e.NewValue);

        // images already loaded at the old DPI are loaded again
        _ = view.ReloadBitmapsAsync();
    }

    public int ImageDpi
    {
        get => (int) GetValue(ImageDpiProperty);
        set => SetValue(ImageDpiProperty, value);
    }

    private readonly Dictionary<string, CanvasBitmap> _bitmapCache = new();

    // plays the EffekseerEffect sprites; made the first time one is drawn
    private readonly EffekseerRenderer _effekseer = new();
    private readonly object _lock = new();
    private double _actualFps;
    private ObservableCollection<PictureBox>? _cachedSprites;

    public event EventHandler<CanvasAnimatedUpdateEventArgs>? GameUpdate;

    public event EventHandler<CanvasAnimatedDrawEventArgs>? GameDraw;

    public GameCanvasView()
    {
        InitializeComponent();

        InternalCanvas.CreateResources += (s, e) => { e.TrackAsyncAction(CreateResourcesAsync(s).AsAsyncAction()); };

        InternalCanvas.Update += (s, e) =>
        {
            _actualFps = 1.0 / e.Timing.ElapsedTime.TotalSeconds;
            GameUpdate?.Invoke(this, e);

            var callback = _cachedCallback;
            if (callback is null) return;
            callback.Invoke(s, e);
        };

        InternalCanvas.Draw += OnDrawInternal;

        UpdateInterval();
    }

    private static void OnTargetFpsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((GameCanvasView) d).UpdateInterval();
    }

    private void UpdateInterval()
    {
        InternalCanvas.TargetElapsedTime = TimeSpan.FromMilliseconds(UpdateRate);
    }

    private static void OnSpritesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (GameCanvasView) d;

        if (e.OldValue is ObservableCollection<PictureBox> oldCollection)
        {
            oldCollection.CollectionChanged -= view.OnSpritesCollectionChanged;
        }

        if (e.NewValue is ObservableCollection<PictureBox> newCollection)
        {
            // Cache the collection reference for thread-safe access from draw thread
            view._cachedSprites = newCollection;

            newCollection.CollectionChanged += view.OnSpritesCollectionChanged;

            // Manually trigger load for existing items in the collection
            // This handles the case where sprites are added to the collection before binding
            if (newCollection.Count > 0)
            {
                view.OnSpritesCollectionChanged(newCollection,
                    new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add,
                        newCollection.ToList()));
            }
        }
        else
        {
            view._cachedSprites = null;
        }
    }

    private async void OnSpritesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            // When sprites are added, load their bitmaps
            case NotifyCollectionChangedAction.Add when e.NewItems != null:
            {
                // If the control hasn't created its Win2D device yet (e.g. sprites are
                // added before the canvas is loaded/rendered, as happens when a popup's
                // canvas is populated on open), skip loading here. CreateResourcesAsync
                // will load every sprite once the device is available.
                if (!InternalCanvas.ReadyToDraw) break;

                foreach (var path in e.NewItems.OfType<PictureBox>().SelectMany(ImagePaths))
                {
                    // Check if already loaded
                    lock (_lock)
                    {
                        if (_bitmapCache.ContainsKey(path)) continue;
                    }

                    var fullPath = Path.IsPathRooted(path)
                        ? path
                        : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);

                    CanvasBitmap bitmap;
                    try
                    {
                        bitmap = await LoadBitmapAsync(InternalCanvas, fullPath);
                    }
                    catch
                    {
                        // Device may have been lost between the ready check and the load;
                        // CreateResourcesAsync will reload the sprite when resources are recreated.
                        continue;
                    }

                    lock (_lock)
                    {
                        _bitmapCache[path] = bitmap;
                    }
                }

                break;
            }
            // When sprites are removed, dispose their bitmaps
            case NotifyCollectionChangedAction.Remove when e.OldItems != null:
            {
                foreach (var path in e.OldItems.OfType<PictureBox>().SelectMany(ImagePaths))
                {
                    lock (_lock)
                    {
                        if (!_bitmapCache.TryGetValue(path, out var bitmap)) continue;
                        bitmap.Dispose();
                        _bitmapCache.Remove(path);
                    }
                }

                break;
            }
        }
    }

    private async Task CreateResourcesAsync(ICanvasAnimatedControl sender)
    {
        // Don't clear the cache - this was causing the issue!
        // Instead, only load bitmaps that aren't already cached

        var sprites = _cachedSprites;
        if (sprites is not null)
        {
            Debug.WriteLine($"[DEBUG_LOG] Loading {sprites.Count} sprites");

            // Create a snapshot to avoid collection modified exceptions
            var spriteList = sprites.ToArray();

            foreach (var path in spriteList.SelectMany(ImagePaths))
            {
                // Skip if already loaded
                bool alreadyLoaded;
                lock (_lock)
                {
                    alreadyLoaded = _bitmapCache.ContainsKey(path);
                }

                if (alreadyLoaded) continue;

                var fullPath = Path.IsPathRooted(path)
                    ? path
                    : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);

                var bitmap = await LoadBitmapAsync(sender, fullPath);

                lock (_lock)
                {
                    _bitmapCache[path] = bitmap;
                }

                Debug.WriteLine($"[DEBUG_LOG] Loaded bitmap: {path}");
            }
        }
    }

    // the images a sprite draws with: its picture and its mask
    private static IEnumerable<string> ImagePaths(PictureBox? sprite)
    {
        if (sprite is null) yield break;
        if (!string.IsNullOrEmpty(sprite.ImagePath)) yield return sprite.ImagePath;
        if (!string.IsNullOrEmpty(sprite.MaskPath)) yield return sprite.MaskPath;
        if (!string.IsNullOrEmpty(sprite.HeldWaterPath)) yield return sprite.HeldWaterPath;
    }

    // the sprite's mask when it has one and it's loaded (call inside the lock)
    private CanvasBitmap? MaskOf(PictureBox sprite) =>
        !string.IsNullOrEmpty(sprite.MaskPath) && _bitmapCache.TryGetValue(sprite.MaskPath, out var mask) ? mask : null;

    // the sprite's held water image when it has one and it's loaded (call inside the lock)
    private CanvasBitmap? HeldWaterOf(PictureBox sprite) =>
        !string.IsNullOrEmpty(sprite.HeldWaterPath) && _bitmapCache.TryGetValue(sprite.HeldWaterPath, out var water) ? water : null;

    // the file's own DPI unless ImageDpi is set
    private IAsyncOperation<CanvasBitmap> LoadBitmapAsync(ICanvasResourceCreator creator, string fullPath)
    {
        return _cachedImageDpi > 0
            ? CanvasBitmap.LoadAsync(creator, fullPath, _cachedImageDpi)
            : CanvasBitmap.LoadAsync(creator, fullPath);
    }

    private async Task ReloadBitmapsAsync()
    {
        lock (_lock)
        {
            foreach (var bitmap in _bitmapCache.Values) bitmap.Dispose();
            _bitmapCache.Clear();
        }

        // without a device yet CreateResourcesAsync loads everything once there is one
        if (!InternalCanvas.ReadyToDraw) return;
        await CreateResourcesAsync(InternalCanvas);
    }

    private void OnDrawInternal(ICanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
    {
        try
        {
            GameDraw?.Invoke(this, args);

            // Use cached sprites to avoid COM exception from accessing dependency property on background thread
            var sprites = _cachedSprites;

            lock (_lock)
            {
                // Seed the accumulator with the background "scene": the clear color and the
                // anchor overlay. This way blend-mode sprites composite against the actual
                // background (e.g. the grey canvas) as well as the sprites beneath them,
                // instead of blending against transparency and disappearing.
                var accumulator = new CanvasRenderTarget(sender, sender.Size);
                using (var seedDs = accumulator.CreateDrawingSession())
                {
                    seedDs.Clear(_cachedClearColor);
                    if (_cachedAnchorColor.A > 0 && _cachedAnchorRect is { Width: > 0, Height: > 0 })
                    {
                        seedDs.FillRectangle(_cachedAnchorRect, _cachedAnchorColor);
                    }
                }

                try
                {
                    if (sprites is not null)
                    {
                        // Snapshot the collection so concurrent UI-thread mutations
                        // (Clear/Add during a rebuild) can't throw "Collection was modified"
                        var spriteSnapshot = sprites.ToArray();

                        var seconds = args.Timing.TotalTime.TotalSeconds;
                        var lightMap = spriteSnapshot.OfType<LightMap>().FirstOrDefault();
                        _effekseer.BeginFrame(sender.Device, seconds);

                        // the ground rows of the map art, once a SceneDepth is reached: pictures after it with a
                        // GroundRow are hidden where the art stands nearer the camera
                        CanvasRenderTarget? groundRows = null;
                        foreach (var sprite in spriteSnapshot)
                        {
                            // the darkness, pushed back by every light in the sprites
                            if (sprite is LightMap darkness)
                            {
                                var lit = DrawLightMap(sender, accumulator, darkness, spriteSnapshot);
                                accumulator.Dispose();
                                accumulator = lit;
                                continue;
                            }

                            // with a light map, a light has already lifted the darkness: only its glow is added here
                            if (sprite.IsLight && lightMap is not null)
                            {
                                if (lightMap.Glow <= 0.0f || !_bitmapCache.TryGetValue(sprite.ImagePath, out var glowBitmap)) continue;

                                using var glowDs = accumulator.CreateDrawingSession();
                                glowDs.Blend = CanvasBlend.Add;
                                DrawSprite(glowDs, sender, glowBitmap, sprite, MaskOf(sprite), lightMap.Glow);
                                continue;
                            }

                            // an Effekseer effect draws onto the scene with Direct3D
                            if (sprite is EffekseerEffect effekseerEffect)
                            {
                                _effekseer.Draw(sender.Device, accumulator, effekseerEffect);
                                continue;
                            }

                            // who is in front, for the pictures after it
                            if (sprite is SceneDepth depth)
                            {
                                groundRows?.Dispose();
                                groundRows = GroundRows(sender, accumulator, depth);
                                continue;
                            }

                            // water covers the floor drawn before it
                            if (sprite is Water water)
                            {
                                water.Draw(sender, accumulator, seconds);
                                continue;
                            }

                            // a waterfall comes down over the wall drawn before it
                            if (sprite is Waterfall waterfall)
                            {
                                Clipped(sender, accumulator, waterfall, () => waterfall.Draw(sender, accumulator, seconds));
                                continue;
                            }

                            // the drops splashes throw up, over everything before it
                            if (sprite is WaterSpray spray)
                            {
                                spray.Draw(accumulator, seconds);
                                continue;
                            }

                            // a distortion bends everything drawn before it
                            if (sprite is Distortion distortion)
                            {
                                Clipped(sender, accumulator, distortion, () => Distort(sender, accumulator, distortion, seconds));
                                continue;
                            }

                            // lightning adds its light onto the scene
                            if (sprite is Lightning lightning)
                            {
                                lightning.Draw(sender, accumulator);
                                continue;
                            }

                            // fog drifts over the scene
                            if (sprite is Fog fog)
                            {
                                fog.Draw(sender, accumulator, seconds);
                                continue;
                            }

                            // smoke draws its puffs over the scene
                            if (sprite is Smoke smoke)
                            {
                                smoke.Draw(sender, accumulator);
                                continue;
                            }

                            // a screen transition redraws everything before it as the transition (put it last)
                            if (sprite is ScreenTransition transition)
                            {
                                transition.Draw(sender, accumulator);
                                continue;
                            }

                            // weather draws its particles straight onto the scene
                            if (sprite is Weather weather)
                            {
                                using var weatherDs = accumulator.CreateDrawingSession();
                                weather.Draw(weatherDs, accumulator.Size, seconds);
                                continue;
                            }

                            if (string.IsNullOrEmpty(sprite.ImagePath)) continue;
                            if (!_bitmapCache.TryGetValue(sprite.ImagePath, out var bitmap)) continue;

                            var blend = sprite.BlendMode?.GetAttribute<BlendModeAttribute>()?.BlendMode;
                            if (blend is not null)
                            {
                                // Blend this sprite against everything accumulated so far (the scene)
                                using var foreground = new CanvasRenderTarget(sender, sender.Size);
                                using (var fgDs = foreground.CreateDrawingSession())
                                {
                                    fgDs.Clear(Colors.Transparent);
                                    DrawSprite(fgDs, sender, bitmap, sprite, MaskOf(sprite), 1.0f, HeldWaterOf(sprite), seconds, groundRows);
                                }

                                using var effect = new BlendEffect
                                {
                                    Background = accumulator,
                                    Foreground = foreground,
                                    Mode = blend.Value
                                };

                                var blended = new CanvasRenderTarget(sender, sender.Size);
                                using (var ds = blended.CreateDrawingSession())
                                {
                                    ds.Clear(Colors.Transparent);
                                    ds.DrawImage(effect);
                                }

                                accumulator.Dispose();
                                accumulator = blended;
                            }
                            else
                            {
                                // Standard rendering: draw straight onto the accumulated scene
                                using var ds = accumulator.CreateDrawingSession();
                                DrawSprite(ds, sender, bitmap, sprite, MaskOf(sprite), 1.0f, HeldWaterOf(sprite), seconds, groundRows);
                            }
                        }

                        _effekseer.EndFrame(sender.Device);
                        groundRows?.Dispose();
                    }

                    // Draw the final accumulated result to the screen
                    args.DrawingSession.DrawImage(accumulator);
                }
                finally
                {
                    accumulator.Dispose();
                }
            }

            // Draw the selection highlight on top of everything else
            if (_cachedSelectionColor.A > 0 && _cachedSelectionRect is { Width: > 0, Height: > 0 })
            {
                args.DrawingSession.DrawRectangle(_cachedSelectionRect, _cachedSelectionColor, _cachedSelectionThickness);
            }

            if (_cachedShowFps)
            {
                args.DrawingSession.DrawText($"FPS: {_actualFps:F1}", 10, 40, Colors.Yellow);
            }
        }
        catch (Exception ex)
        {
            // Draw error message on screen
            try
            {
                args.DrawingSession.DrawText($"ERROR: {ex.Message}", 10, 10, Colors.Red);
            }
            catch
            {
                // If we can't even draw the error, just ignore
            }
        }
    }

    // bends the scene inside the distortion's area: the area is redrawn from the scene through the displacement map,
    // then copied back over itself. The scene's edge is stretched outward so a wave at the edge of the screen doesn't
    // pull in emptiness
    // a sprite that paints straight onto the scene, kept inside its Clip shape: the scene is kept from before, the sprite
    // draws, then outside the shape the scene from before goes back
    private static void Clipped(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, PictureBox sprite, Action draw)
    {
        if (sprite.Clip is not { Count: >= 3 } clip)
        {
            draw();
            return;
        }

        var size = scene.Size;
        using var before = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, scene.Dpi);
        using (var ds = before.CreateDrawingSession())
        {
            ds.Blend = CanvasBlend.Copy;
            ds.DrawImage(scene);
        }

        draw();

        // the shape on the canvas, and the rest of the canvas round it
        var scaleX = sprite.ScaleX <= 0 ? 1.0f : sprite.ScaleX;
        var scaleY = sprite.ScaleY <= 0 ? 1.0f : sprite.ScaleY;
        var corners = clip.Select(p => new Vector2(sprite.X + (p.X * scaleX), sprite.Y + (p.Y * scaleY))).ToArray();
        using var shape = Microsoft.Graphics.Canvas.Geometry.CanvasGeometry.CreatePolygon(sender, corners);
        using var screen = Microsoft.Graphics.Canvas.Geometry.CanvasGeometry.CreateRectangle(sender, 0, 0, (float) size.Width, (float) size.Height);
        using var outside = screen.CombineWith(shape, Matrix3x2.Identity, Microsoft.Graphics.Canvas.Geometry.CanvasGeometryCombine.Exclude);
        using var inMask = Mask(sender, size, scene.Dpi, shape);
        using var outMask = Mask(sender, size, scene.Dpi, outside);

        // inside the shape what the sprite drew, outside it the scene from before (premultiplied, so the two add up)
        using var after = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, scene.Dpi);
        using (var ds = after.CreateDrawingSession())
        {
            ds.Blend = CanvasBlend.Copy;
            ds.DrawImage(scene);
        }

        using var drawn = new AlphaMaskEffect { Source = after, AlphaMask = inMask };
        using var kept = new AlphaMaskEffect { Source = before, AlphaMask = outMask };
        using var both = new ArithmeticCompositeEffect { Source1 = drawn, Source2 = kept, MultiplyAmount = 0, Source1Amount = 1, Source2Amount = 1, Offset = 0 };
        using var result = scene.CreateDrawingSession();
        result.Blend = CanvasBlend.Copy;
        result.DrawImage(both);
    }

    private static CanvasRenderTarget Mask(ICanvasResourceCreatorWithDpi sender, Size size, float dpi, Microsoft.Graphics.Canvas.Geometry.CanvasGeometry geometry)
    {
        var mask = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, dpi);
        using var ds = mask.CreateDrawingSession();
        ds.Clear(Colors.Transparent);
        ds.FillGeometry(geometry, Colors.White);
        return mask;
    }

    private static void Distort(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, Distortion distortion, double seconds)
    {
        if (distortion.Strength == 0.0f) return;

        var area = distortion.Area;
        area.Intersect(new Rect(0, 0, scene.Size.Width, scene.Size.Height));
        if (area.IsEmpty || area.Width < 1 || area.Height < 1) return;

        // the map covers the distortion's whole area, the part on screen is cut from it
        var full = distortion.Area;
        var map = distortion.BuildMap(seconds);
        using var mapBitmap = CanvasBitmap.CreateFromBytes(sender, map.Pixels, map.Width, map.Height, DirectXPixelFormat.B8G8R8A8UIntNormalized, 96);
        var place = Matrix3x2.CreateScale((float) (full.Width / map.Width), (float) (full.Height / map.Height)) *
                    Matrix3x2.CreateTranslation((float) full.X, (float) full.Y);
        using var placed = new Transform2DEffect
        {
            Source = mapBitmap,
            TransformMatrix = place,
            InterpolationMode = CanvasImageInterpolation.Linear
        };
        using var border = new BorderEffect
        {
            Source = scene,
            ExtendX = CanvasEdgeBehavior.Clamp,
            ExtendY = CanvasEdgeBehavior.Clamp
        };
        using var displaced = new DisplacementMapEffect
        {
            Source = border,
            Displacement = placed,
            Amount = distortion.Strength * 2.0f,
            XChannelSelect = EffectChannelSelect.Red,
            YChannelSelect = EffectChannelSelect.Green
        };

        using var patch = new CanvasRenderTarget(sender, (float) area.Width, (float) area.Height);
        using (var ds = patch.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);
            ds.DrawImage(displaced, new Vector2((float) -area.X, (float) -area.Y));
        }

        using var sceneDs = scene.CreateDrawingSession();
        sceneDs.Blend = CanvasBlend.Copy;
        sceneDs.DrawImage(patch, new Vector2((float) area.X, (float) area.Y));
        if (map.Glow is null) return;

        // the light edge goes over the bent picture
        sceneDs.Blend = CanvasBlend.SourceOver;
        using var glowBitmap = CanvasBitmap.CreateFromBytes(sender, map.Glow, map.Width, map.Height, DirectXPixelFormat.B8G8R8A8UIntNormalized, 96);
        sceneDs.DrawImage(glowBitmap, full, new Rect(0, 0, map.Width, map.Height), 1.0f, CanvasImageInterpolation.Linear);
    }

    private static ICanvasImage Tint(ICanvasImage image, Rect viewport, PictureBox sprite, List<IDisposable> disposables)
    {
        var bounds = new Rect(0, 0, viewport.Width, viewport.Height);
        var color = Color.FromArgb(255, sprite.TintColor.R, sprite.TintColor.G, sprite.TintColor.B);

        // the colour in the picture's shape: a flat colour masked by the picture's alpha
        var flat = new ColorSourceEffect { Color = color };
        var flatCropped = new CropEffect { Source = flat, SourceRectangle = bounds };
        var shaped = new AlphaMaskEffect { Source = flatCropped, AlphaMask = image };
        disposables.Add(flat);
        disposables.Add(flatCropped);
        disposables.Add(shaped);

        ICanvasImage tinted = shaped;
        if (sprite.TintBlendMode?.GetAttribute<BlendModeAttribute>()?.BlendMode is { } mode)
        {
            // blended with the picture, then cut to its pixels again (a blend can spill past them)
            var blend = new BlendEffect { Background = image, Foreground = shaped, Mode = mode };
            var cut = new AlphaMaskEffect { Source = blend, AlphaMask = image };
            disposables.Add(blend);
            disposables.Add(cut);
            tinted = cut;
        }

        // the strength mixes the picture and its tinted self
        var strength = Math.Clamp(sprite.TintStrength, 0.0f, 1.0f);
        var mixed = new ArithmeticCompositeEffect
        {
            Source1 = image,
            Source2 = tinted,
            MultiplyAmount = 0.0f,
            Source1Amount = 1.0f - strength,
            Source2Amount = strength,
            Offset = 0.0f
        };
        disposables.Add(mixed);
        return mixed;
    }

    // the light map: a picture filled with the ambient darkness, every light added into it, then the scene multiplied
    // by it. Lights saturate at white, so the most a light can do is show the scene as it is
    // the picture cut by its mask: the mask's area is stretched over the picture, its brightness becomes the
    // picture's alpha (white shows, black or transparent hides), and anything outside the mask image is hidden
    private static ICanvasImage Masked(ICanvasResourceCreator sender, ICanvasImage image, CanvasBitmap mask, Rect? area,
        Rect viewport, float dpi, List<IDisposable> disposables)
    {
        var whole = new Rect(0, 0, mask.Size.Width, mask.Size.Height);
        var wanted = area ?? whole;
        var shape = new CanvasRenderTarget(sender, (float) viewport.Width, (float) viewport.Height, dpi);
        disposables.Add(shape);
        using (var ds = shape.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);
            var source = wanted;
            source.Intersect(whole);
            if (!source.IsEmpty && source.Width > 0 && source.Height > 0 && wanted.Width > 0 && wanted.Height > 0)
            {
                var sx = viewport.Width / wanted.Width;
                var sy = viewport.Height / wanted.Height;
                var target = new Rect((source.X - wanted.X) * sx, (source.Y - wanted.Y) * sy, source.Width * sx, source.Height * sy);
                ds.DrawImage(mask, target, source);
            }
        }

        var alpha = new LuminanceToAlphaEffect { Source = shape };
        disposables.Add(alpha);
        var cut = new AlphaMaskEffect { Source = image, AlphaMask = alpha };
        disposables.Add(cut);
        return cut;
    }

    // the picture cut across at a waterline: fully shown on one side, hidden on the other, fading over the softness
    // the picture cut across where it meets the water: fully shown on one side, hidden on the other, fading over the
    // softness. Across the middle WaterlineWidth the line follows the front of the ring the water makes around a body,
    // lowest in the middle (nearest the viewer) and WaterlineCurve higher at its sides
    private static ICanvasImage CutAtWaterline(ICanvasResourceCreator sender, ICanvasImage image, Rect viewport,
        PictureBox sprite, float line, float dpi, List<IDisposable> disposables)
    {
        var columns = Math.Max(1, (int) Math.Ceiling(viewport.Width * dpi / 96.0));
        var rows = Math.Max(1, (int) Math.Ceiling(viewport.Height * dpi / 96.0));
        var pixel = 96.0f / dpi;
        var soft = Math.Max(sprite.WaterlineSoftness, 0.01f);
        var halfWidth = Math.Max(sprite.WaterlineWidth / 2.0f, 0.01f);
        var curve = Math.Max(sprite.WaterlineCurve, 0.0f);
        var middle = (float) viewport.Width / 2.0f;
        var above = sprite.WaterlineSide == WaterlineSide.Above;

        // where the line is in each column
        var lineAt = new float[columns];
        for (var x = 0; x < columns; x++)
        {
            var across = Math.Min(1.0f, Math.Abs(((x + 0.5f) * pixel) - middle) / halfWidth);
            lineAt[x] = line - (curve * (1.0f - MathF.Sqrt(1.0f - (across * across))));
        }

        var bytes = new byte[columns * rows * 4];
        for (var y = 0; y < rows; y++)
        {
            var py = (y + 0.5f) * pixel;
            for (var x = 0; x < columns; x++)
            {
                // 1 well above the line, 0 well below it
                var t = Math.Clamp(((lineAt[x] - py) / soft) + 0.5f, 0.0f, 1.0f);
                var alpha = (byte) Math.Round((above ? t : 1.0f - t) * 255.0f);
                var i = ((y * columns) + x) * 4;
                bytes[i] = alpha;
                bytes[i + 1] = alpha;
                bytes[i + 2] = alpha;
                bytes[i + 3] = alpha;
            }
        }

        var shape = CanvasBitmap.CreateFromBytes(sender, bytes, columns, rows, DirectXPixelFormat.B8G8R8A8UIntNormalized,
            dpi, CanvasAlphaMode.Premultiplied);
        disposables.Add(shape);
        var cut = new AlphaMaskEffect { Source = image, AlphaMask = shape };
        disposables.Add(cut);
        return cut;
    }

    // the occlusion shader, read once from the library
    private static byte[]? _occlusionShader;

    // the map art's ground rows laid over the scene, pixel for pixel: red the map row the ground under each pixel stands
    // at, far back where there's no art with heights
    private static CanvasRenderTarget? GroundRows(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, SceneDepth depth)
    {
        var rows = depth.RowsBitmap(scene.Device);
        if (rows is null) return null;

        var target = new CanvasRenderTarget(sender, (float) scene.Size.Width, (float) scene.Size.Height, scene.Dpi,
            DirectXPixelFormat.R32G32B32A32Float, CanvasAlphaMode.Premultiplied);
        using var ds = target.CreateDrawingSession();
        ds.Clear(new Vector4(SceneDepth.Never, 0, 0, 1));
        ds.Blend = CanvasBlend.Copy;
        var placed = new Rect(depth.X, depth.Y, rows.SizeInPixels.Width * depth.ScaleX, rows.SizeInPixels.Height * depth.ScaleY);
        ds.DrawImage(rows, placed, new Rect(0, 0, rows.SizeInPixels.Width, rows.SizeInPixels.Height), 1.0f, CanvasImageInterpolation.NearestNeighbor);
        return target;
    }

    // the picture with the parts behind the map art taken away: the scene's ground rows are moved under the picture
    // (it's drawn at its X and Y) and compared with its own (see Shaders\Occlusion.hlsl)
    private static ICanvasImage Occlude(ICanvasImage image, ICanvasImage groundRows, PictureBox sprite, float groundRow, List<IDisposable> disposables)
    {
        if (_occlusionShader is null)
        {
            using var stream = typeof(GameCanvasView).Assembly.GetManifestResourceStream("MercuryLibrary.Shaders.Occlusion.bin")
                               ?? throw new InvalidOperationException("The occlusion shader isn't in the library.");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            _occlusionShader = memory.ToArray();
        }

        var under = new Transform2DEffect
        {
            Source = groundRows,
            TransformMatrix = Matrix3x2.CreateTranslation(-sprite.X, -sprite.Y),
            InterpolationMode = CanvasImageInterpolation.NearestNeighbor,
            BufferPrecision = CanvasBufferPrecision.Precision32Float
        };
        disposables.Add(under);
        var effect = new PixelShaderEffect(_occlusionShader)
        {
            Source1 = image,
            Source2 = under,
            BufferPrecision = CanvasBufferPrecision.Precision32Float
        };
        disposables.Add(effect);
        effect.Properties["GroundRow"] = groundRow;
        return effect;
    }

    // the held water's shader, read once from the library
    private static byte[]? _heldWaterShader;

    // the picture with its held water drawn in: the water image is cut to the same viewport, so it lines up with the
    // picture pixel for pixel (see Shaders\HeldWater.hlsl)
    private static ICanvasImage HoldWater(ICanvasResourceCreator sender, ICanvasImage image, CanvasBitmap water, Rect viewport,
        PictureBox sprite, float dpi, double seconds, List<IDisposable> disposables)
    {
        var cut = new CanvasRenderTarget(sender, (float) viewport.Width, (float) viewport.Height, dpi);
        disposables.Add(cut);
        using (var ds = cut.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);
            ds.Blend = CanvasBlend.Copy;
            ds.DrawImage(water, new Rect(0, 0, viewport.Width, viewport.Height), viewport, 1.0f, CanvasImageInterpolation.NearestNeighbor);
        }

        if (_heldWaterShader is null)
        {
            using var stream = typeof(GameCanvasView).Assembly.GetManifestResourceStream("MercuryLibrary.Shaders.HeldWater.bin")
                               ?? throw new InvalidOperationException("The held water shader isn't in the library.");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            _heldWaterShader = memory.ToArray();
        }

        var style = sprite.HeldWaterStyle ?? WaterStyle.ClearRiver;
        var effect = new PixelShaderEffect(_heldWaterShader)
        {
            Source1 = image,
            Source2 = cut,
            Source2Mapping = SamplerCoordinateMapping.Offset,
            Source2Interpolation = CanvasImageInterpolation.NearestNeighbor,
            MaxSamplerOffset = 2
        };
        disposables.Add(effect);
        var p = effect.Properties;
        p["Level"] = sprite.HeldWaterLevel;
        p["Time"] = (float) (seconds % 3000.0);
        p["DeepPixels"] = sprite.HeldWaterDeep;
        p["PixelScale"] = dpi / 96.0f;
        p["Tint"] = style.Tint;
        p["ShoreBrightness"] = style.ShoreBrightness;
        p["ShoreReach"] = style.ShoreReach;
        p["DeepStart"] = style.DeepStart;
        p["DeepEnd"] = style.DeepEnd;
        p["DeepColor"] = style.DeepColor;
        p["Murk"] = style.Murk;
        p["SurfaceColor"] = style.SurfaceColor;
        p["GlintColor"] = style.GlintColor;
        p["GlintSize"] = style.GlintSize;
        p["GlintStretch"] = style.GlintStretch;
        return effect;
    }

    private CanvasRenderTarget DrawLightMap(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, LightMap lightMap,
        PictureBox[] sprites)
    {
        using var light = new CanvasRenderTarget(sender, scene.Size);
        using (var ds = light.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(255, lightMap.Ambient.R, lightMap.Ambient.G, lightMap.Ambient.B));
            ds.Blend = CanvasBlend.Add;
            foreach (var sprite in sprites)
            {
                if (!sprite.IsLight || string.IsNullOrEmpty(sprite.ImagePath)) continue;
                if (_bitmapCache.TryGetValue(sprite.ImagePath, out var bitmap)) DrawSprite(ds, sender, bitmap, sprite, MaskOf(sprite));
            }
        }

        using var effect = new BlendEffect { Background = scene, Foreground = light, Mode = BlendEffectMode.Multiply };
        var lit = new CanvasRenderTarget(sender, scene.Size);
        using (var ds = lit.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);
            ds.DrawImage(effect);
        }

        return lit;
    }

    // opacity scales the sprite's own opacity (a light's glow is drawn at a share of it). heldWater is the sprite's held
    // water image, drawn at the clock's seconds
    private static void DrawSprite(CanvasDrawingSession session, ICanvasResourceCreator sender, CanvasBitmap bitmap,
        PictureBox sprite, CanvasBitmap? mask, float opacity = 1.0f, CanvasBitmap? heldWater = null, double seconds = 0.0,
        ICanvasImage? groundRows = null)
    {
        var viewport = sprite.Viewport ?? new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height);
        var disposables = new List<IDisposable>();

        try
        {
            // Normalize the (possibly cropped) source to a 0,0 origin so transforms operate on a known size
            var cropped = new CanvasRenderTarget(sender, (float) viewport.Width, (float) viewport.Height, bitmap.Dpi);
            disposables.Add(cropped);
            using (var croppedSession = cropped.CreateDrawingSession())
            {
                croppedSession.Clear(Colors.Transparent);
                croppedSession.DrawImage(bitmap, new Rect(0, 0, viewport.Width, viewport.Height), viewport);
            }

            ICanvasImage image = cropped;

            // Mask: cut away what the mask hides, before anything moves the pixels
            if (mask is not null)
            {
                image = Masked(sender, image, mask, sprite.MaskViewport, viewport, bitmap.Dpi, disposables);
            }

            // Held water: the water standing inside the picture, before anything recolours or moves the pixels
            if (heldWater is not null && sprite.HeldWaterLevel > 0.0f)
            {
                image = HoldWater(sender, image, heldWater, viewport, sprite, bitmap.Dpi, seconds, disposables);
            }

            // Waterline: only the part above (or below) the water's surface
            if (sprite.Waterline is { } waterline)
            {
                image = CutAtWaterline(sender, image, viewport, sprite, waterline, bitmap.Dpi, disposables);
            }

            // Color adjustments (neutral values are 0, matching the AnimationEffect defaults)
            if (sprite.Hue != 0.0f)
            {
                var hue = new HueRotationEffect
                {
                    Source = image,
                    Angle = sprite.Hue * MathF.PI
                };
                disposables.Add(hue);
                image = hue;
            }

            if (sprite.Saturation != 0.0f)
            {
                var saturation = new SaturationEffect
                {
                    Source = image,
                    Saturation = Math.Clamp(1.0f + sprite.Saturation, 0.0f, 1.0f)
                };
                disposables.Add(saturation);
                image = saturation;
            }

            if (sprite.Contrast != 0.0f)
            {
                var contrast = new ContrastEffect
                {
                    Source = image,
                    Contrast = Math.Clamp(sprite.Contrast, -1.0f, 1.0f)
                };
                disposables.Add(contrast);
                image = contrast;
            }

            if (sprite.Brightness != 0.0f)
            {
                var brightness = new ExposureEffect
                {
                    Source = image,
                    Exposure = sprite.Brightness
                };
                disposables.Add(brightness);
                image = brightness;
            }

            // Tint: a flat colour cut to the picture's own pixels, blended with it, then mixed in by the strength.
            // Done on the cropped picture before scaling, so the cut matches the pixels exactly
            if (sprite.TintStrength > 0.0f)
            {
                image = Tint(image, viewport, sprite, disposables);
            }

            // Scale and rotation about the sprite center
            if (sprite.ScaleX != 1.0f || sprite.ScaleY != 1.0f || sprite.Rotate != 0.0f)
            {
                var center = new Vector2((float) (viewport.Width / 2.0), (float) (viewport.Height / 2.0));
                var matrix = Matrix3x2.CreateScale(sprite.ScaleX, sprite.ScaleY, center) *
                             Matrix3x2.CreateRotation(sprite.Rotate * MathF.PI / 180.0f, center);

                var transform = new Transform2DEffect
                {
                    Source = image,
                    TransformMatrix = matrix
                };
                disposables.Add(transform);
                image = transform;
            }

            // Opacity (1.0 = 100%)
            var shown = sprite.Opacity * opacity;
            if (shown != 1.0f)
            {
                var fade = new OpacityEffect
                {
                    Source = image,
                    Opacity = Math.Clamp(shown, 0.0f, 1.0f)
                };
                disposables.Add(fade);
                image = fade;
            }

            // Ground row: hidden where the map art in front of it stands nearer the camera
            if (groundRows is not null && sprite.GroundRow is { } groundRow)
            {
                image = Occlude(image, groundRows, sprite, groundRow, disposables);
            }

            session.DrawImage(image, new Vector2(sprite.X, sprite.Y));
        }
        finally
        {
            for (var i = disposables.Count - 1; i >= 0; i--)
            {
                disposables[i].Dispose();
            }
        }
    }
}
