using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// One stretch of water: a rectangle (map pixels) with a floor, the height of its banks, a flow and how wide its sloping
/// shore is. Heights are in whatever units the game uses for levels; only the differences matter.
/// </summary>
/// <param name="Bounds">where the water can be, in map pixels from the water's top left corner</param>
/// <param name="Floor">the height of the floor in the middle</param>
/// <param name="Bank">the height of the floor at the edge: it slopes from Floor up to Bank across the shore</param>
/// <param name="Flow">which way and how fast it runs, map pixels a second (zero is still water)</param>
/// <param name="Shore">how wide the sloping shore is, map pixels. Small for a channel between walls, wide for a beach</param>
/// <param name="Body">the body of water it belongs to: regions with the same body share one level and fill and drain
/// together (a canal and the lake it runs into, drawn as a few rectangles). None uses the water's own Level</param>
/// <param name="Rough">rapids, 0 (none) to 1: standing waves that stay put over the rocks while the water runs through
/// them, and pale lumps of churned water carried downstream. Give the region a fast Flow too</param>
/// <param name="Outline">a shape for the region: its corners in order round the edge, map pixels from the water's top
/// left like Bounds (which should be the box round them). The water is only inside it, and the shore slopes in from its
/// edge. None, or fewer than three corners, is the whole of Bounds</param>
public sealed record WaterRegion(Rect Bounds, float Floor, float Bank, Vector2 Flow, float Shore = 32.0f, string? Body = null,
    float Rough = 0.0f, IReadOnlyList<Vector2>? Outline = null);

/// <summary>
/// Water drawn from code. Put it in the canvas' Sprites like any picture, after the floor it covers (an underlayment
/// picture, underwater props) and before the ground with the hole the water shows through: it's drawn over everything
/// before it in the list.
///
/// Give it regions (see <see cref="WaterRegion"/>) and a Level. Wherever the level is above the floor there's water, as
/// deep as the difference, so raising or lowering Level fills or drains it, and changing Level a little every update
/// lets the player watch the water go down. Regions can be put in bodies of water, each with its own level (SetLevel):
/// two canals in one room can drain separately, while a canal and its lake drawn as several rectangles drain together.
/// What the water has just left stays wet with its underwater colours, and gets its own back as it dries: the ground over
/// the style's GroundDrySeconds, props lying on it (PictureBox.IsProp) over its PropDrySeconds. For something standing in
/// the water and drawn after it, <see cref="DryingAt"/> says how wet it still is.
/// The look comes from Style: the floor shows through tinted, brighter in the shallows and darker in the deep, bent by
/// the swell, with optional shoreline ripples (ShowRipples) on the floor of the shallows; rivers carry their glints
/// downstream. The ripples stay on the water and place themselves from its depth, so they follow the shore as the level
/// changes.
///
/// Splash adds rings spreading out from a point on the water (a footstep, something dropped in); bigger splashes also
/// throw up drops, drawn by <see cref="Spray"/>: put that in the Sprites too, over the characters. DepthAt says how deep
/// the water is at a point, so a game can tell who is standing in it.
///
/// X and Y are the top left corner on the canvas, Width and Height the size in map pixels, ScaleX and ScaleY how big a
/// map pixel is on the canvas. The pattern is fixed to the map, so move X and Y with the camera like the map's pictures.
/// </summary>
public class Water : PictureBox
{
    #region Constants

    // map pixels a field texel covers: the field is smooth, so it doesn't need every pixel
    private const int TexelSize = 4;

    private const string ShaderResource = "MercuryLibrary.Shaders.Water.bin";

    // the shader draws this many splashes at once, a new one replaces the oldest
    private const int SplashSlots = 8;
    private const int ContactSlots = 4;

    // how much shorter the ring around a body is than it is wide, seen from above at the map's angle
    public const float ContactSquash = 0.5f;

    // a splash at least this big throws up drops
    private const float DropSize = 0.7f;

    // how many rows of the floor plan can be empty inside one piece of art
    private const int PlanGap = 4;

    #endregion

    #region Fields

    private static byte[]? _shaderCode;

    private readonly Lock _lock = new();
    private IReadOnlyList<WaterRegion> _regions = [];
    private CanvasBitmap? _field;
    private CanvasDevice? _fieldDevice;
    private bool _fieldDirty = true;
    private bool _bitmapDirty = true;
    private Half[] _fieldValues = [];
    private float[] _bed = [];
    private float[] _flowX = [];
    private float[] _flowY = [];
    private float[] _rough = [];
    private readonly List<SplashState> _splashes = [];
    private readonly Dictionary<object, ContactState> _contacts = [];
    private readonly Dictionary<object, ChopState> _chops = [];
    private readonly Random _random = new();
    private int _fieldTexelsX;
    private int _fieldTexelsY;
    private float _bedMin;
    private float _bedRange = 1.0f;
    private float _maxFlow = 1.0f;
    private PixelShaderEffect? _effect;

    // which body each texel's water belongs to (-1 is dry land), each region's body, and the bodies' names (0 is the
    // regions without one, which use Level)
    private int[] _texelBody = [];
    private float[] _cover = [];
    private Half[]? _coveredField;
    private Half[]? _coveredFrom;
    private int[] _regionBody = [];
    private string[] _bodyNames = [string.Empty];
    private float _dry;

    // the levels bodies were given (one not in it uses Level) and when each was last at every height
    private readonly Dictionary<string, float> _bodyLevels = [];
    private readonly Dictionary<string, WaterMemory> _memories = [];

    // the surface and wet line at every texel, and the levels they were made from (rebuilt only when those change)
    private float[] _levelTexels = [];
    private float[] _wetTexels = [];
    private float[] _builtLevels = [];
    private float[] _builtWet = [];
    private CanvasBitmap? _levelBitmap;

    // the real waves, which cells of them are water (rebuilt when the levels change), and their picture for the shader
    private readonly WaterWaves _waves = new();
    private int _levelVersion;
    private int _wavesVersion = -1;
    private float _wavesWidth = -1;
    private float _wavesHeight = -1;
    private bool _wavesMoving;
    private CanvasBitmap? _waveBitmap;
    private CanvasDevice? _waveDevice;
    private CanvasDevice? _levelDevice;
    private bool _levelBitmapDirty = true;
    private Half[]? _shownLevels;
    private int _shownVersion;

    // how wet the ground and props still are at every texel, made again a few times a second while anything is drying
    private CanvasBitmap? _wetBitmap;
    private CanvasDevice? _wetDevice;
    private double _wetSeconds = double.MinValue;
    private Half[]? _wetValues;
    private Half[]? _wetShown;

    // the ground's own heights (optional), and their picture for the shader: red the height between HeightMin and
    // HeightMin + HeightRange, blue 1 where there is one
    private SceneHeights? _heights;
    private CanvasBitmap? _heightBitmap;
    private CanvasDevice? _heightDevice;

    #endregion

    #region Properties

    // the size the regions live in, in map pixels
    public float Width
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fieldDirty = true;
        }
    }

    public float Height
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fieldDirty = true;
        }
    }

    public IReadOnlyList<WaterRegion> Regions
    {
        get => _regions;
        set
        {
            lock (_lock)
            {
                _regions = [.. value];
                _fieldDirty = true;
            }

            OnPropertyChanged();
        }
    }

    /// <summary>
    /// The ground's own heights under the water, the same size as the water (map pixels) and lined up with it, in the
    /// regions' units (see <see cref="SceneHeights"/>). Optional: inside a region, every pixel with a height is under
    /// water wherever its body's level is above that height, in place of the region's Floor, Bank and Shore, so the
    /// water fills the real terrain and its shore is wherever the level meets it. The regions still say where water
    /// can be: a pixel outside every region is never water, however low. Pixels with no height, and water with no
    /// heights at all, use the regions' floors as before.
    /// </summary>
    public SceneHeights? Heights
    {
        get => _heights;
        set
        {
            lock (_lock)
            {
                if (ReferenceEquals(_heights, value)) return;
                _heights = value;
                _heightBitmap?.Dispose();
                _heightBitmap = null;
                _fieldDirty = true;
            }

            OnPropertyChanged();
        }
    }

    /// <summary>
    /// How many map pixels up the screen one unit of height shows, the art's scale (the same as a
    /// <see cref="SceneDepth"/>'s). With <see cref="Heights"/> it lets the shoreline ripples tell where art stands in the
    /// water from where it only covers water behind it, so they ring the foot of a spire and don't climb its sides.
    /// 0 (the default) treats every edge of raised art as a shore.
    /// </summary>
    public float RowsPerUnit
    {
        get;
        set
        {
            lock (_lock)
            {
                if (!SetField(ref field, value)) return;
                _heightBitmap?.Dispose();
                _heightBitmap = null;
            }
        }
    }

    // the height of the water's surface, in the regions' units, for the regions without a body and any body not given
    // a level of its own
    public float Level
    {
        get;
        set => SetField(ref field, value);
    }

    // everything below this is still at least a little wet, for the regions without a body. It follows Level up straight
    // away and falls after it as things dry, from the top down
    public float WetLevel => WetLevelOf(null);

    public WaterStyle Style
    {
        get;
        set => SetField(ref field, value);
    } = WaterStyle.Sea;

    // the shoreline ripples: light on the floor of the shallows along the shore
    public bool ShowRipples
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // splashes make real waves instead of drawn rings: the water is pushed down where something lands and springs back,
    // and the waves it sends out travel, bounce off each other and die away at the shores. Drops still fly
    public bool RealSplashes
    {
        get;
        set => SetField(ref field, value);
    }

    // the drops big splashes throw up. Put it in the Sprites over the characters, so drops landing on the bank show
    public WaterSpray Spray => field ??= new WaterSpray(this);

    #endregion

    #region Methods

    // all the ground dry at once, for a map just loaded or a level set without the player watching
    public void DryOut()
    {
        lock (_lock) _memories.Clear();
    }

    // the level of a body of water. None (or a body never given one) is Level
    public float LevelOf(string? body)
    {
        lock (_lock) return !string.IsNullOrEmpty(body) && _bodyLevels.TryGetValue(body, out var level) ? level : Level;
    }

    // sets one body of water's level: every region in it fills or drains together. Change it a little every update to
    // watch it go down. A body no region has yet is kept for when one does
    public void SetLevel(string body, float level)
    {
        if (string.IsNullOrEmpty(body))
        {
            Level = level;
            return;
        }

        lock (_lock) _bodyLevels[body] = level;
    }

    // forgets every body's own level, so they all use Level again
    public void ClearLevels()
    {
        lock (_lock) _bodyLevels.Clear();
    }

    // the line a body's ground is wet up to
    public float WetLevelOf(string? body)
    {
        lock (_lock)
        {
            var level = LevelOf(body);
            var longest = Math.Max(Style.GroundDrySeconds, Style.PropDrySeconds);
            return _memories.TryGetValue(body ?? string.Empty, out var memory) ? Math.Max(memory.WetTop(longest), level) : level;
        }
    }

    /// <summary>
    /// How wet something standing at a point (map pixels) still is after the water there went down, for a picture drawn after
    /// the water: a post, or a rock rising out of it. Turn its Height into rows of the picture the way the waterline is
    /// worked out from <see cref="DepthAt"/>, and give the picture its Wetness, WetTop, WetBottom and WetStyle.
    /// </summary>
    public WaterDrying DryingAt(float x, float y, bool isProp = true)
    {
        lock (_lock)
        {
            BuildIfDirty();
            if (_bed.Length == 0) return default;

            var tx = Math.Clamp((int) (x / TexelSize), 0, _fieldTexelsX - 1);
            var ty = Math.Clamp((int) (y / TexelSize), 0, _fieldTexelsY - 1);
            var b = _texelBody[(ty * _fieldTexelsX) + tx];
            if (b < 0 || !_memories.TryGetValue(_bodyNames[b], out var memory)) return default;

            var seconds = isProp ? Style.PropDrySeconds : Style.GroundDrySeconds;
            var bed = BedAt(x, y);
            var top = memory.WetTop(seconds);
            var surface = Math.Max(LevelOf(_bodyNames[b]), bed);
            return top <= surface + 0.001f ? default : new WaterDrying(top - bed, memory.WetnessAt(surface + 0.001f, seconds));
        }
    }

    // how deep the water is at a point (map pixels), in the regions' units. 0 or less is dry
    public float DepthAt(float x, float y)
    {
        lock (_lock)
        {
            BuildIfDirty();
            if (_bed.Length == 0) return 0;

            UpdateLevelTexels();
            return Sample(_levelTexels, x, y) - BedAt(x, y);
        }
    }

    /// <summary>
    /// Which way and how fast the water runs at a point (map pixels), in map pixels a second: the same current that
    /// carries the swell and the splashes, slower by the banks and blended where regions meet. Zero where it's dry or
    /// still. Use it to push a swimmer downstream.
    /// </summary>
    public Vector2 FlowAt(float x, float y)
    {
        lock (_lock)
        {
            BuildIfDirty();
            if (_bed.Length == 0) return Vector2.Zero;

            UpdateLevelTexels();
            if (Sample(_levelTexels, x, y) - BedAt(x, y) <= 0) return Vector2.Zero;
            return new Vector2(Sample(_flowX, x, y), Sample(_flowY, x, y));
        }
    }

    /// <summary>
    /// Rings spreading out from a point on the water (map pixels). Size 0.3 is a footstep, 1 something dropped in, 2 a
    /// boulder; from 0.7 up it throws up drops too. Nothing happens where it's dry, and it returns whether it splashed.
    /// </summary>
    public bool Splash(float x, float y, float size = 1.0f)
    {
        if (size <= 0 || DepthAt(x, y) <= 0) return false;

        lock (_lock)
        {
            if (_splashes.Count >= SplashSlots) _splashes.RemoveAt(0);
            // the rings drift with the current, a river carries them downstream
            var splash = new SplashState(x, y, size, new Vector2(Sample(_flowX, x, y), Sample(_flowY, x, y)) * 0.8f)
            {
                Rings = !RealSplashes
            };
            if (RealSplashes) PrepareWaves();
            // the water is pressed into a bowl as it goes in, which then collapses into the waves
            if (RealSplashes) _waves.Strike(x, y, 5.0f + (8.0f * size), 5.6f * size, 0.14f + (0.06f * size));
            if (size >= DropSize) AddDrops(splash);
            _splashes.Add(splash);
        }

        return true;
    }

    /// <summary>
    /// Something standing or moving in the water (map pixels): the front of it at the waterline (x, y, the point nearest
    /// the viewer) and how wide it is there. The surface rises against it in a thin rim of light, and small rings leave
    /// it, trailing behind it while it moves. Call it every frame it's in the water, with the same key, and
    /// <see cref="RemoveContact"/> when it leaves; one not updated for half a second goes by itself. Up to 4 show at once.
    /// To meet the rim, cut its picture with Waterline at the same point, WaterlineWidth the same width and
    /// WaterlineCurve width * ContactSquash / 2.
    /// </summary>
    public void SetContact(object key, float x, float y, float width)
    {
        lock (_lock)
        {
            if (!_contacts.TryGetValue(key, out var contact))
            {
                contact = new ContactState { X = x, Y = y };
                _contacts[key] = contact;
            }

            contact.X = x;
            contact.Y = y;
            contact.Width = Math.Max(width, 1.0f);
            contact.Touched = Environment.TickCount64;
        }
    }

    public void RemoveContact(object key)
    {
        lock (_lock) _contacts.Remove(key);
    }

    /// <summary>
    /// Something falling into the water at a point (map pixels): over `seconds` it presses a bowl into the surface,
    /// `radius` across and `depth` deep in the middle (5 is about a stone), then the hollow collapses and real waves come
    /// out of it that travel, cross other waves and die away at the shores. Nothing happens where it's dry.
    /// </summary>
    public void Push(float x, float y, float radius, float depth, float seconds = 0.2f)
    {
        if (DepthAt(x, y) <= 0) return;

        lock (_lock)
        {
            PrepareWaves();
            _waves.Strike(x, y, radius, depth, seconds);
        }
    }

    /// <summary>
    /// Water pouring into this water (map pixels), such as a waterfall landing: the middle of the line it lands on, how
    /// wide it is and how hard it comes down (0 to 1). Every moment it shoves the surface down in uneven spots along that
    /// line, so the water heaves there in real waves that spread out, run into each other and calm as they cross the
    /// water. Call it every frame with the same key (a Waterfall does it for you through ChopInto), or RemoveChop; one
    /// not updated for half a second goes by itself.
    /// </summary>
    public void SetChop(object key, float x, float y, float width, float strength = 1.0f)
    {
        lock (_lock)
        {
            if (!_chops.TryGetValue(key, out var chop))
            {
                chop = new ChopState();
                _chops[key] = chop;
            }

            chop.X = x;
            chop.Y = y;
            chop.Width = Math.Max(width, 1.0f);
            chop.Strength = Math.Clamp(strength, 0.0f, 1.0f);
            chop.Touched = Environment.TickCount64;
        }
    }

    public void RemoveChop(object key)
    {
        lock (_lock) _chops.Remove(key);
    }

    #endregion

    #region Drawing

    // draws the water over the scene inside its area
    // props is where the scene has something lying on the floor (its alpha), none when nothing is
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, double seconds, CanvasRenderTarget? props = null)
    {
        lock (_lock)
        {
            UpdateWet(seconds);
            UpdateSplashes(seconds);
            UpdateContacts(seconds);
            if (_regions.Count == 0 || Width <= 0 || Height <= 0 || ScaleX <= 0 || ScaleY <= 0) return;
            UpdateWaves(seconds);

            var screen = new Rect(0, 0, scene.Size.Width, scene.Size.Height);
            var full = new Rect(X, Y, Width * ScaleX, Height * ScaleY);
            var area = full;
            area.Intersect(screen);
            if (area.IsEmpty || area.Width < 1 || area.Height < 1) return;

            var field = Field(scene.Device);
            if (field is null) return;
            var levels = LevelBitmap(scene.Device);
            if (levels is null) return;

            // the field stretched over the water's place on the scene, so the shader reads it pixel for pixel. Outside
            // it the floor is as high as it goes: dry
            using var fieldTarget = new CanvasRenderTarget(sender, (float) screen.Width, (float) screen.Height, scene.Dpi,
                DirectXPixelFormat.R16G16B16A16Float, CanvasAlphaMode.Premultiplied);
            using (var ds = fieldTarget.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(255, 128, 128, 255));
                ds.Blend = CanvasBlend.Copy;
                var placed = new Rect(X, Y, _fieldTexelsX * TexelSize * ScaleX, _fieldTexelsY * TexelSize * ScaleY);
                ds.DrawImage(field, placed, new Rect(0, 0, _fieldTexelsX, _fieldTexelsY), 1.0f, CanvasImageInterpolation.Linear);
            }

            // each pixel's surface and wet line, laid over the scene the same way. Outside it there's no water
            using var levelTarget = new CanvasRenderTarget(sender, (float) screen.Width, (float) screen.Height, scene.Dpi,
                DirectXPixelFormat.R16G16B16A16Float, CanvasAlphaMode.Premultiplied);
            using (var ds = levelTarget.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(255, 0, 0, 0));
                ds.Blend = CanvasBlend.Copy;
                var placed = new Rect(X, Y, _fieldTexelsX * TexelSize * ScaleX, _fieldTexelsY * TexelSize * ScaleY);
                ds.DrawImage(levels, placed, new Rect(0, 0, _fieldTexelsX, _fieldTexelsY), 1.0f, CanvasImageInterpolation.Linear);
            }

            // the waves' heights laid over the scene the same way (flat outside them, and while the water is still)
            using var waveTarget = new CanvasRenderTarget(sender, (float) screen.Width, (float) screen.Height, scene.Dpi,
                DirectXPixelFormat.R16G16B16A16Float, CanvasAlphaMode.Premultiplied);
            using (var ds = waveTarget.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(255, 128, 0, 0));
                var waves = _wavesMoving ? WaveBitmap(scene.Device) : null;
                if (waves is not null)
                {
                    ds.Blend = CanvasBlend.Copy;
                    var placed = new Rect(X, Y, _waves.Columns * WaterWaves.Cell * ScaleX, _waves.Rows * WaterWaves.Cell * ScaleY);
                    ds.DrawImage(waves, placed, new Rect(0, 0, _waves.Columns, _waves.Rows), 1.0f, CanvasImageInterpolation.Linear);
                }
            }

            // the ground's heights laid over the scene the same way, pixel for pixel (none outside them, and without heights)
            using var heightTarget = new CanvasRenderTarget(sender, (float) screen.Width, (float) screen.Height, scene.Dpi,
                DirectXPixelFormat.R16G16B16A16Float, CanvasAlphaMode.Premultiplied);
            using (var ds = heightTarget.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(255, 255, 0, 0));
                var heights = HeightBitmap(scene.Device);
                if (heights is not null)
                {
                    ds.Blend = CanvasBlend.Copy;
                    ds.DrawImage(heights, new Rect(X, Y, Width * ScaleX, Height * ScaleY), new Rect(0, 0, _heights!.Width, _heights.Height), 1.0f,
                        CanvasImageInterpolation.Linear);
                }
            }

            // the scene's edge stretched outward, so the wobble at the edge of the screen doesn't pull in emptiness
            using var border = new BorderEffect { Source = scene, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
            var dpiScale = scene.Dpi / 96.0f;
            var pixelScale = ScaleX * dpiScale;
            var style = Style;
            var effect = _effect ??= new PixelShaderEffect(ShaderCode());
            effect.Source1 = border;
            effect.Source1Mapping = SamplerCoordinateMapping.Offset;
            effect.Source1Interpolation = CanvasImageInterpolation.Linear;
            // the wobble (a tilt of at most 2.5) pulls the floor this far, and the shallows measure the shore's slope 8 map pixels each way
            effect.MaxSamplerOffset = (int) MathF.Ceiling(Math.Max(style.Wobble * 2.5f * 1.42f, 8.0f) * pixelScale) + 2;
            // the field's edge stretched outward too: the shore is measured a few pixels to each side, and past the screen's
            // edge it has to read the nearest pixel, not emptiness
            using var fieldBorder = new BorderEffect { Source = fieldTarget, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
            effect.Source2 = fieldBorder;
            effect.Source2Mapping = SamplerCoordinateMapping.Offset;
            effect.Source2Interpolation = CanvasImageInterpolation.Linear;
            using var levelBorder = new BorderEffect { Source = levelTarget, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
            effect.Source3 = levelBorder;
            effect.Source3Mapping = SamplerCoordinateMapping.Offset;
            effect.Source3Interpolation = CanvasImageInterpolation.Linear;
            using var waveBorder = new BorderEffect { Source = waveTarget, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
            effect.Source4 = waveBorder;
            effect.Source4Mapping = SamplerCoordinateMapping.Offset;
            effect.Source4Interpolation = CanvasImageInterpolation.Linear;
            using var heightBorder = new BorderEffect { Source = heightTarget, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
            effect.Source5 = heightBorder;
            effect.Source5Mapping = SamplerCoordinateMapping.Offset;
            effect.Source5Interpolation = CanvasImageInterpolation.Linear;

            // how wet what the water left still is, laid over the scene the same way. A single dry pixel when it's all dry
            var drying = WetBitmap(scene.Device, seconds);
            using var wetTarget = drying is null || props is null ? new CanvasRenderTarget(sender, 1, 1, scene.Dpi) : null;
            if (wetTarget is not null)
            {
                using var ds = wetTarget.CreateDrawingSession();
                ds.Clear(Color.FromArgb(0, 0, 0, 0));
            }

            using var wetPlaced = drying is null
                ? null
                : new Transform2DEffect
                {
                    Source = drying,
                    TransformMatrix = Matrix3x2.CreateScale(TexelSize * ScaleX, TexelSize * ScaleY) * Matrix3x2.CreateTranslation(X, Y),
                    InterpolationMode = CanvasImageInterpolation.Linear,
                    BorderMode = EffectBorderMode.Hard,
                    BufferPrecision = CanvasBufferPrecision.Precision16Float
                };
            using var wetBorder = new BorderEffect
            {
                Source = (ICanvasImage?) wetPlaced ?? wetTarget!, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp
            };
            effect.Source6 = wetBorder;
            effect.Source6Mapping = SamplerCoordinateMapping.Offset;
            effect.Source6Interpolation = CanvasImageInterpolation.Linear;
            using var propBorder = new BorderEffect { Source = props ?? wetTarget!, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
            effect.Source7 = propBorder;
            effect.Source7Mapping = SamplerCoordinateMapping.Offset;
            effect.Source7Interpolation = CanvasImageInterpolation.Linear;
            SetProperties(effect.Properties, style, seconds, dpiScale, pixelScale);

            try
            {
                using var patch = new CanvasRenderTarget(sender, (float) area.Width, (float) area.Height, scene.Dpi);
                using (var ds = patch.CreateDrawingSession())
                {
                    ds.Clear(Color.FromArgb(0, 0, 0, 0));
                    ds.DrawImage(effect, new Vector2((float) -area.X, (float) -area.Y));
                }

                using var sceneDs = scene.CreateDrawingSession();
                sceneDs.Blend = CanvasBlend.Copy;
                sceneDs.DrawImage(patch, new Vector2((float) area.X, (float) area.Y));
            }
            finally
            {
                effect.Source1 = null;
                effect.Source2 = null;
                effect.Source3 = null;
                effect.Source4 = null;
                effect.Source5 = null;
                effect.Source6 = null;
                effect.Source7 = null;
            }
        }
    }

    private void SetProperties(IDictionary<string, object> p, WaterStyle style, double seconds, float dpiScale, float pixelScale)
    {
        // kept within a long repeat, so the clock's numbers stay small however long the game runs
        p["Time"] = (float) (seconds % 3000.0);
        p["LevelMin"] = LevelMin;
        p["LevelRange"] = LevelRange;
        p["BedMin"] = _bedMin;
        p["BedRange"] = _bedRange;
        p["MaxFlow"] = _maxFlow;
        p["HasHeights"] = _heights is null ? 0.0f : 1.0f;
        p["HeightMin"] = _heights?.Min ?? 0.0f;
        p["HeightRange"] = HeightRange;
        p["Origin"] = new Vector2(X * dpiScale, Y * dpiScale);
        p["PixelScale"] = pixelScale;

        p["DeepDepth"] = style.DeepDepth;
        p["Tint"] = style.Tint;
        p["ShoreBrightness"] = style.ShoreBrightness;
        p["ShoreReach"] = style.ShoreReach;
        p["Pivot"] = style.Pivot;
        p["BandStart"] = style.BandStart;
        p["BandEnd"] = style.BandEnd;
        p["BandContrast"] = style.BandContrast;
        p["BandTint"] = style.BandTint;
        p["DeepStart"] = style.DeepStart;
        p["DeepEnd"] = style.DeepEnd;
        p["DeepColor"] = style.DeepColor;
        p["Murk"] = style.Murk;
        p["SurfaceColor"] = style.SurfaceColor;
        p["GlintColor"] = style.GlintColor;
        p["GlintSize"] = style.GlintSize;
        p["GlintStretch"] = style.GlintStretch;
        p["RippleColor"] = style.RippleColor;
        p["RippleStrength"] = ShowRipples ? style.RippleStrength : 0.0f;
        p["WaveSize"] = style.WaveSize;
        p["Wobble"] = style.Wobble;
        p["ShallowWidth"] = style.ShallowWidth;
        p["RapidsSpeed"] = style.RapidsSpeed;
        p["RoughColor"] = style.RoughColor;
        p["RoughStrength"] = style.RoughStrength;
        p["WetDarkness"] = style.WetDarkness;
        style.Bed.Apply(p);
        p["EdgeSoftness"] = style.EdgeSoftness;

        // the bodies in the water: the middle of the ring around each and its radii, and which way it moves
        var contacts = _contacts.Values.Take(ContactSlots).ToList();
        for (var i = 0; i < ContactSlots; i++)
        {
            var contact = i < contacts.Count ? contacts[i] : null;
            if (contact is null)
            {
                p[$"Contact{i}"] = Vector4.Zero;
                p[$"ContactMove{i}"] = Vector4.Zero;
                continue;
            }

            var rx = contact.Width / 2.0f;
            var ry = rx * ContactSquash;
            p[$"Contact{i}"] = new Vector4(contact.X, contact.Y - ry, rx, ry);
            p[$"ContactMove{i}"] = new Vector4(contact.Velocity.X, contact.Velocity.Y, 0, 0);
        }

        // the real waves: on while anything is moving, one cell apart on the scene
        p["WaveOn"] = _wavesMoving ? 1.0f : 0.0f;
        p["WaveCell"] = WaterWaves.Cell * pixelScale;

        // empty slots are given an age below zero, which the shader skips
        for (var i = 0; i < SplashSlots; i++)
        {
            var splash = i < _splashes.Count ? _splashes[i] : null;
            p[$"Splash{i}"] = splash is null || !splash.Rings
                ? new Vector4(0, 0, -1, 0)
                : RingSlot(splash, (float) (seconds - splash.Start));
        }
    }

    // each body's ring and its movement, worked out on the canvas' clock and smoothed so a step doesn't jerk the wake
    private void UpdateContacts(double seconds)
    {
        var now = Environment.TickCount64;
        foreach (var key in _contacts.Where(x => now - x.Value.Touched > 500).Select(x => x.Key).ToList()) _contacts.Remove(key);

        foreach (var contact in _contacts.Values)
        {
            if (double.IsNaN(contact.LastSeconds))
            {
                contact.LastX = contact.X;
                contact.LastY = contact.Y;
                contact.LastSeconds = seconds;
                continue;
            }

            var elapsed = (float) (seconds - contact.LastSeconds);
            if (elapsed <= 0) continue;
            var moved = new Vector2(contact.X - contact.LastX, contact.Y - contact.LastY) / elapsed;
            var t = Math.Clamp(elapsed * 6.0f, 0.0f, 1.0f);
            contact.Velocity += (moved - contact.Velocity) * t;
            contact.LastX = contact.X;
            contact.LastY = contact.Y;
            contact.LastSeconds = seconds;
        }
    }

    // the waves' grid matches the water's size, and knows which cells are water at the current levels
    private void PrepareWaves()
    {
        BuildIfDirty();
        UpdateLevelTexels();
        if (_wavesWidth != Width || _wavesHeight != Height)
        {
            _waves.Resize(Width, Height);
            _wavesWidth = Width;
            _wavesHeight = Height;
            _wavesVersion = -1;
        }

        if (_wavesVersion == _levelVersion || _levelTexels.Length == 0) return;

        _waves.SetWet((x, y) =>
        {
            var tx = Math.Clamp((int) (x / TexelSize), 0, _fieldTexelsX - 1);
            var ty = Math.Clamp((int) (y / TexelSize), 0, _fieldTexelsY - 1);
            var i = (ty * _fieldTexelsX) + tx;
            return _levelTexels[i] - _bed[i] > 0.02f;
        });
        _wavesVersion = _levelVersion;
    }

    // steps the waves on, with every pouring falls shoving the water where it lands
    private void UpdateWaves(double seconds)
    {
        var now = Environment.TickCount64;
        foreach (var key in _chops.Where(x => now - x.Value.Touched > 500).Select(x => x.Key).ToList()) _chops.Remove(key);
        var pouring = _chops.Values.Where(x => x.Strength > 0).ToList();
        if (pouring.Count == 0 && !_waves.Moving)
        {
            _wavesMoving = false;
            return;
        }

        PrepareWaves();
        _wavesMoving = _waves.Update(seconds, pouring.Count == 0 ? null : () => PourIn(pouring));
    }

    // a step of water landing: uneven shoves along each line, more and harder the more water there is
    private void PourIn(List<ChopState> pouring)
    {
        foreach (var chop in pouring)
        {
            var count = Math.Max(1, (int) MathF.Round(chop.Width / WaterWaves.Cell * 0.12f * chop.Strength));
            for (var k = 0; k < count; k++)
            {
                var x = chop.X + (((float) _random.NextDouble() - 0.5f) * chop.Width);
                var spread = ((float) _random.NextDouble() + (float) _random.NextDouble() - 1.0f) * 3.0f;
                var radius = WaterWaves.Cell * (1.0f + (1.5f * (float) _random.NextDouble()));
                var amount = (0.25f + (0.5f * (float) _random.NextDouble())) * chop.Strength * 0.45f;
                _waves.Shove(x, chop.Y + spread, radius, amount);
            }
        }
    }

    // the waves' heights as a picture, one pixel a cell, updated every frame they move
    private CanvasBitmap WaveBitmap(CanvasDevice device)
    {
        var bytes = _waves.Pixels();
        if (_waveBitmap is null || !ReferenceEquals(_waveDevice, device) ||
            (int) _waveBitmap.SizeInPixels.Width != _waves.Columns || (int) _waveBitmap.SizeInPixels.Height != _waves.Rows)
        {
            _waveBitmap?.Dispose();
            _waveBitmap = CanvasBitmap.CreateFromBytes(device, bytes, _waves.Columns, _waves.Rows,
                DirectXPixelFormat.R16G16B16A16Float, 96, CanvasAlphaMode.Premultiplied);
            _waveDevice = device;
        }
        else
        {
            _waveBitmap.SetPixelBytes(bytes);
        }

        return _waveBitmap;
    }

    private static Vector4 RingSlot(SplashState splash, float age)
    {
        var centre = new Vector2(splash.X, splash.Y) + (splash.Drift * age);
        return new Vector4(centre.X, centre.Y, age, splash.Size);
    }

    // a new splash starts on the canvas' clock the first time it's drawn, and goes once its rings and drops are done
    private void UpdateSplashes(double seconds)
    {
        foreach (var splash in _splashes)
        {
            if (double.IsNaN(splash.Start)) splash.Start = seconds;
        }

        _splashes.RemoveAll(x => seconds - x.Start > Math.Max(x.Life, x.DropLife));
    }

    // drops thrown up and out, falling back under gravity
    private void AddDrops(SplashState splash)
    {
        var count = (int) Math.Min(26, 8 + (10 * splash.Size));
        var power = MathF.Sqrt(splash.Size);
        for (var i = 0; i < count; i++)
        {
            var angle = (float) (_random.NextDouble() * Math.PI * 2);
            var outward = (18.0f + (36.0f * (float) _random.NextDouble())) * power;
            var up = (95.0f + (75.0f * (float) _random.NextDouble())) * power;
            var radius = (1.3f + (1.2f * (float) _random.NextDouble())) * Math.Min(1.6f, 0.8f + (0.3f * splash.Size));
            splash.Drops.Add(new SplashDrop(MathF.Cos(angle) * outward, MathF.Sin(angle) * outward, up, radius));
            splash.DropLife = Math.Max(splash.DropLife, 2 * up / SplashDrop.Gravity);
        }
    }

    // the drops in the air now, in canvas pixels, with how faded they are and where on the water they came from, in map
    // pixels. Called by the spray while drawing
    internal List<(Vector2 Position, float Radius, float Alpha, Vector2 From)> Drops(double seconds)
    {
        var drops = new List<(Vector2, float, float, Vector2)>();
        lock (_lock)
        {
            foreach (var splash in _splashes)
            {
                if (double.IsNaN(splash.Start)) continue;
                var t = (float) (seconds - splash.Start);
                foreach (var drop in splash.Drops)
                {
                    var height = (drop.Up * t) - (0.5f * SplashDrop.Gravity * t * t);
                    if (t < 0 || height < 0) continue;

                    // seen from above at an angle: moving towards or away from the viewer shows as half as far
                    var x = splash.X + (drop.Out.X * t);
                    var y = splash.Y + (drop.Out.Y * t * 0.5f) - height;
                    var alpha = Math.Clamp(1.2f - (t / (2 * drop.Up / SplashDrop.Gravity)), 0, 1);
                    drops.Add((new Vector2(X + (x * ScaleX), Y + (y * ScaleY)), drop.Radius * ScaleX, alpha, new Vector2(splash.X, splash.Y)));
                }
            }
        }

        return drops;
    }

    // each body remembers when it was last at every height, for what it leaves to dry by
    private void UpdateWet(double seconds)
    {
        BuildIfDirty();
        var longest = Math.Max(Style.GroundDrySeconds, Style.PropDrySeconds);
        foreach (var name in _bodyNames)
        {
            if (!_memories.TryGetValue(name, out var memory)) _memories[name] = memory = new WaterMemory();
            memory.Update(LevelOf(name), seconds, longest);
        }
    }

    // levels are kept in the level picture between these, a little below the lowest floor and above the dry land. Land no
    // region covers has the lowest, so it's under the ground's lowest spot too: ground deeper than this water stays dry
    private float LevelMin => Math.Min(_bedMin, _heights?.Min ?? _bedMin) - 1.0f;

    private float LevelRange => Math.Max(_dry + 1.0f - LevelMin, 0.001f);

    // every texel's surface and wet line from its body's, made again only when a body's level or wet line moved
    private void UpdateLevelTexels()
    {
        if (_texelBody.Length == 0) return;

        var count = _bodyNames.Length;
        var levels = new float[count];
        var wets = new float[count];
        for (var b = 0; b < count; b++)
        {
            var body = _bodyNames[b].Length == 0 ? null : _bodyNames[b];
            levels[b] = LevelOf(body);
            wets[b] = WetLevelOf(body);
        }

        if (_levelTexels.Length == _texelBody.Length && levels.AsSpan().SequenceEqual(_builtLevels) && wets.AsSpan().SequenceEqual(_builtWet)) return;

        _builtLevels = levels;
        _builtWet = wets;
        var level = new float[_texelBody.Length];
        var wet = new float[_texelBody.Length];
        for (var i = 0; i < level.Length; i++)
        {
            var b = _texelBody[i];
            level[i] = b < 0 ? LevelMin : levels[b];
            wet[i] = b < 0 ? LevelMin : wets[b];
        }

        // smoothed among the water texels, so where two bodies meet the surface steps over a few pixels, not a hard line
        Soften(level, _texelBody, _fieldTexelsX, _fieldTexelsY, 2);
        Soften(wet, _texelBody, _fieldTexelsX, _fieldTexelsY, 2);
        _levelTexels = level;
        _wetTexels = wet;
        _levelBitmapDirty = true;
        _levelVersion++;
    }

    // the level picture: red the surface, green the wet line, both between LevelMin and LevelMin + LevelRange; blue
    // the rapids
    private CanvasBitmap? LevelBitmap(CanvasDevice device)
    {
        UpdateLevelTexels();
        if (_levelTexels.Length == 0) return null;
        if (!_levelBitmapDirty && _levelBitmap is not null && ReferenceEquals(_levelDevice, device)) return _levelBitmap;

        _levelBitmap?.Dispose();
        var pixels = MemoryMarshal.AsBytes(LevelValues(_levelTexels, _wetTexels, _ => 1.0f).AsSpan()).ToArray();
        _levelBitmap = CanvasBitmap.CreateFromBytes(device, pixels, _fieldTexelsX, _fieldTexelsY, DirectXPixelFormat.R16G16B16A16Float, 96, CanvasAlphaMode.Premultiplied);
        _levelDevice = device;
        _levelBitmapDirty = false;
        return _levelBitmap;
    }

    private float[] Raw(float[] ofBodies) => [.. _texelBody.Select(x => x < 0 ? LevelMin : ofBodies[x])];

    private Half[] LevelValues(float[] levels, float[] wets, Func<int, float> alpha)
    {
        var values = new Half[_levelTexels.Length * 4];
        for (var i = 0; i < _levelTexels.Length; i++)
        {
            values[(i * 4) + 0] = (Half) Math.Clamp((levels[i] - LevelMin) / LevelRange, 0, 1);
            values[(i * 4) + 1] = (Half) Math.Clamp((wets[i] - LevelMin) / LevelRange, 0, 1);
            values[(i * 4) + 2] = (Half) (i < _rough.Length ? _rough[i] : 0.0f);
            values[(i * 4) + 3] = (Half) alpha(i);
        }

        return values;
    }

    // how wet each texel's floor still is, red as ground and green as a prop on it: none when it's all dry. A few times a
    // second is as smooth as drying needs
    private CanvasBitmap? WetBitmap(CanvasDevice device, double seconds)
    {
        if (WetValues(seconds) is not { } values) return null;
        if (_wetBitmap is not null && ReferenceEquals(_wetDevice, device) && ReferenceEquals(_wetShown, values)) return _wetBitmap;

        _wetBitmap?.Dispose();
        _wetBitmap = CanvasBitmap.CreateFromBytes(device, MemoryMarshal.AsBytes(values.AsSpan()).ToArray(), _fieldTexelsX, _fieldTexelsY,
            DirectXPixelFormat.R16G16B16A16Float, 96, CanvasAlphaMode.Premultiplied);
        _wetDevice = device;
        _wetShown = values;
        return _wetBitmap;
    }

    private Half[]? WetValues(double seconds)
    {
        const int steps = 256;
        var bodies = _bodyNames.Select(x => (Level: LevelOf(x), Top: WetLevelOf(x), Memory: _memories.GetValueOrDefault(x))).ToArray();
        if (_texelBody.Length == 0 || Array.TrueForAll(bodies, x => x.Top <= x.Level + 0.0005f)) return null;
        if (_wetValues is not null && Math.Abs(seconds - _wetSeconds) < 0.05 && _wetValues.Length == _texelBody.Length * 4) return _wetValues;

        // each body's wetness by height, from its surface up to where it's dry
        var tables = bodies.Select(x =>
        {
            var table = new Vector2[steps + 1];
            for (var i = 0; i <= steps; i++)
            {
                // the lowest is just over the surface: the shallows' soft edge blends with the ground as it is there
                var height = x.Level + 0.0005f + ((x.Top - x.Level - 0.0005f) * i / steps);
                table[i] = x.Memory is null ? Vector2.Zero : new Vector2(x.Memory.WetnessAt(height, Style.GroundDrySeconds), x.Memory.WetnessAt(height, Style.PropDrySeconds));
            }

            return table;
        }).ToArray();
        var values = new Half[_texelBody.Length * 4];
        for (var i = 0; i < _texelBody.Length; i++)
        {
            var b = _texelBody[i];
            values[(i * 4) + 3] = (Half) 1.0f;
            if (b < 0) continue;

            var (level, top, _) = bodies[b];
            var up = top - level < 0.0005f ? 0.0f : Math.Clamp((_bed[i] - level) / (top - level), 0.0f, 1.0f) * steps;
            var at = Math.Min((int) up, steps - 1);
            var wet = Vector2.Lerp(tables[b][at], tables[b][at + 1], up - at);
            values[(i * 4) + 0] = (Half) wet.X;
            values[(i * 4) + 1] = (Half) wet.Y;
        }

        _wetSeconds = seconds;
        return _wetValues = values;
    }

    /// <summary>
    /// What a 3D scene draws this water from: the same numbers and pictures the flat drawing uses, a moment later. The level
    /// picture's alpha is the number of the body of water. None when there's no water anywhere.
    /// </summary>
    internal WaterShown? Shown(double seconds)
    {
        lock (_lock)
        {
            UpdateWet(seconds);
            UpdateSplashes(seconds);
            UpdateContacts(seconds);
            if (_regions.Count == 0 || Width <= 0 || Height <= 0) return null;

            UpdateWaves(seconds);
            UpdateLevelTexels();
            if (_levelTexels.Length == 0) return null;

            if (_shownLevels is null || _shownVersion != _levelVersion)
            {
                // two bodies that meet stand at their own heights in a scene, with no slope from one to the other
                _shownLevels = LevelValues(Raw(_builtLevels), Raw(_builtWet), i => _texelBody[i]);
                _shownVersion = _levelVersion;
            }

            var numbers = new Dictionary<string, object>();
            SetProperties(numbers, Style, seconds, 1.0f, 1.0f);
            List<WaterBody> bodies = [];
            for (var b = 0; b < _bodyNames.Length; b++)
            {
                var own = _regions.Where((_, i) => _regionBody[i] == b).Select(x => x.Bounds).ToArray();
                if (own.Length == 0) continue;

                var (left, top) = (Math.Max(own.Min(x => x.Left), 0), Math.Max(own.Min(x => x.Top), 0));
                var (right, bottom) = (Math.Min(own.Max(x => x.Right), Width), Math.Min(own.Max(x => x.Bottom), Height));
                if (right > left && bottom > top) bodies.Add(new WaterBody(b, _builtLevels[b], _builtWet[b], new Vector4((float) left, (float) top, (float) right, (float) bottom)));
            }

            if (_coveredField is null || !ReferenceEquals(_coveredFrom, _fieldValues)) (_coveredField, _coveredFrom) = (CoveredField(), _fieldValues);
            return new WaterShown(bodies, numbers, new Vector2(_fieldTexelsX, _fieldTexelsY) * TexelSize, _fieldTexelsX, _fieldTexelsY, _coveredField, _shownLevels, WetValues(seconds),
                _wavesMoving ? _waves.Pixels() : null, _waves.Columns, _waves.Rows);
        }
    }

    /// <summary>How high the water stands at a point (map pixels), whether the ground is under it or not. None where no region is.</summary>
    internal float? SurfaceAt(float x, float y)
    {
        lock (_lock)
        {
            BuildIfDirty();
            if (_texelBody.Length == 0 || x < 0 || y < 0 || x >= Width || y >= Height) return null;

            var body = _texelBody[((int) (y / TexelSize) * _fieldTexelsX) + (int) (x / TexelSize)];
            return body < 0 ? null : LevelOf(_bodyNames[body]);
        }
    }

    private static byte[] ShaderCode()
    {
        if (_shaderCode is not null) return _shaderCode;

        using var stream = typeof(Water).Assembly.GetManifestResourceStream(ShaderResource)
                           ?? throw new InvalidOperationException($"The water shader {ShaderResource} isn't in the library.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return _shaderCode = memory.ToArray();
    }

    #endregion

    #region Field

    // the regions turned into a small picture of flow and floor heights, made again when they change
    private CanvasBitmap? Field(CanvasDevice device)
    {
        BuildIfDirty();
        if (!_bitmapDirty && _field is not null && ReferenceEquals(_fieldDevice, device)) return _field;

        _field?.Dispose();
        _field = null;
        if (_fieldValues.Length == 0) return null;

        var pixels = MemoryMarshal.AsBytes(_fieldValues.AsSpan()).ToArray();
        _field = CanvasBitmap.CreateFromBytes(device, pixels, _fieldTexelsX, _fieldTexelsY, DirectXPixelFormat.R16G16B16A16Float, 96, CanvasAlphaMode.Premultiplied);
        _fieldDevice = device;
        _bitmapDirty = false;
        return _field;
    }

    // the field's numbers are worked out once the regions or size change, before the picture is made from them (the
    // game asks for depths before anything is drawn)
    private void BuildIfDirty()
    {
        if (!_fieldDirty) return;

        _fieldDirty = false;
        _bitmapDirty = true;
        BuildField();
    }

    private void BuildField()
    {
        var columns = (int) Math.Ceiling(Width / TexelSize);
        var rows = (int) Math.Ceiling(Height / TexelSize);
        _fieldTexelsX = columns;
        _fieldTexelsY = rows;
        _fieldValues = [];
        _bed = [];
        _flowX = [];
        _flowY = [];
        _rough = [];
        _texelBody = [];
        _levelTexels = [];
        _wetTexels = [];
        _bodyNames = [string.Empty];
        _regionBody = [];
        if (columns <= 0 || rows <= 0 || _regions.Count == 0) return;

        var count = columns * rows;

        // which region each texel belongs to (the last one listed wins where they overlap), -1 is dry land
        var owner = new int[count];
        Array.Fill(owner, -1);
        for (var r = 0; r < _regions.Count; r++)
        {
            var b = _regions[r].Bounds;
            var outline = _regions[r].Outline is { Count: >= 3 } shape ? shape : null;
            var x0 = Math.Max(0, (int) Math.Floor(b.X / TexelSize));
            var x1 = Math.Min(columns - 1, (int) Math.Ceiling((b.X + b.Width) / TexelSize));
            var y0 = Math.Max(0, (int) Math.Floor(b.Y / TexelSize));
            var y1 = Math.Min(rows - 1, (int) Math.Ceiling((b.Y + b.Height) / TexelSize));
            for (var y = y0; y <= y1; y++)
            {
                var cy = (y + 0.5) * TexelSize;
                if (cy < b.Y || cy >= b.Y + b.Height) continue;
                for (var x = x0; x <= x1; x++)
                {
                    var cx = (x + 0.5) * TexelSize;
                    if (cx < b.X || cx >= b.X + b.Width) continue;
                    if (outline is not null && !Shapes.Inside(outline, (float) cx, (float) cy)) continue;
                    owner[(y * columns) + x] = r;
                }
            }
        }

        _cover = Cover(owner, columns, rows);

        // how far each water texel is from dry land, so the floor slopes up into the shore. The map's edge isn't a
        // shore: a river carries on past it
        var distance = ShoreDistance(owner, columns, rows);

        var dry = _regions.Max(x => Math.Max(x.Bank, x.Floor)) + 1.0f;
        _dry = dry;

        // the bodies of water: 0 is the regions without one, the rest by name
        List<string> names = [string.Empty];
        _regionBody = new int[_regions.Count];
        for (var r = 0; r < _regions.Count; r++)
        {
            var name = _regions[r].Body ?? string.Empty;
            var index = names.IndexOf(name);
            if (index < 0)
            {
                names.Add(name);
                index = names.Count - 1;
            }

            _regionBody[r] = index;
        }

        _bodyNames = [.. names];
        _texelBody = new int[count];
        for (var i = 0; i < count; i++) _texelBody[i] = owner[i] < 0 ? -1 : _regionBody[owner[i]];
        var bed = new float[count];
        var flowX = new float[count];
        var flowY = new float[count];
        var rough = new float[count];
        for (var i = 0; i < count; i++)
        {
            if (owner[i] < 0)
            {
                bed[i] = dry;
                continue;
            }

            var region = _regions[owner[i]];
            var t = Smooth(distance[i] * TexelSize / Math.Max(region.Shore, 1.0f));
            bed[i] = region.Bank + ((region.Floor - region.Bank) * t);

            // slower by the banks than in the middle
            var slow = 0.35f + (0.65f * t);
            flowX[i] = region.Flow.X * slow;
            flowY[i] = region.Flow.Y * slow;
            rough[i] = Math.Clamp(region.Rough, 0.0f, 1.0f);
        }

        // smoothed among the water texels, so neighbouring regions run into each other without a seam
        Soften(bed, owner, columns, rows, 2);

        // the ground's own heights, where there are any, are the floor: each water texel the average of its pixels,
        // so depths, waves and ripples follow the real terrain. Dry land is above the highest of them
        if (_heights is { } heights)
        {
            var highest = float.MinValue;
            for (var i = 0; i < count; i++)
            {
                if (owner[i] < 0) continue;
                var ground = TexelHeight(heights, i % columns, i / columns);
                if (float.IsNaN(ground)) continue;
                bed[i] = ground;
                highest = Math.Max(highest, ground);
            }

            if (highest + 1.0f > dry)
            {
                dry = highest + 1.0f;
                _dry = dry;
                for (var i = 0; i < count; i++)
                {
                    if (owner[i] < 0) bed[i] = dry;
                }
            }
        }

        Soften(flowX, owner, columns, rows, 12);
        Soften(flowY, owner, columns, rows, 12);
        Soften(rough, owner, columns, rows, 6);

        var lowest = float.MaxValue;
        var fastest = 1.0f;
        for (var i = 0; i < count; i++)
        {
            if (owner[i] < 0) continue;
            lowest = Math.Min(lowest, bed[i]);
            fastest = Math.Max(fastest, MathF.Sqrt((flowX[i] * flowX[i]) + (flowY[i] * flowY[i])));
        }

        _bedMin = lowest;
        _bedRange = Math.Max(dry - lowest, 0.001f);
        _maxFlow = fastest;

        // red and green the flow (0.5 is still), blue the floor's height (1 is dry), alpha always 1
        var values = new Half[count * 4];
        for (var i = 0; i < count; i++)
        {
            values[(i * 4) + 0] = (Half) (0.5f + (flowX[i] / (2 * fastest)));
            values[(i * 4) + 1] = (Half) (0.5f + (flowY[i] / (2 * fastest)));
            values[(i * 4) + 2] = (Half) Math.Clamp((bed[i] - lowest) / _bedRange, 0, 1);
            values[(i * 4) + 3] = (Half) 1.0f;
        }

        _fieldValues = values;
        _bed = bed;
        _flowX = flowX;
        _flowY = flowY;
        _rough = rough;
    }

    // how much of each texel the regions cover, 0 to 1. Only the ones at an edge are looked at closer
    private float[] Cover(int[] owner, int columns, int rows)
    {
        const int parts = 4;
        var cover = new float[owner.Length];
        for (var i = 0; i < owner.Length; i++)
        {
            var (x, y) = (i % columns, i / columns);
            var isIn = owner[i] >= 0;
            cover[i] = isIn ? 1 : 0;
            if (!IsEdge()) continue;

            var inside = 0;
            for (var part = 0; part < parts * parts; part++)
            {
                var at = new Vector2((x + (((part % parts) + 0.5f) / parts)) * TexelSize, (y + (((part / parts) + 0.5f) / parts)) * TexelSize);
                if (at.X >= Width || at.Y >= Height ? isIn : _regions.Any(region => IsInside(region, at))) inside++;
            }

            cover[i] = (float) inside / (parts * parts);

            bool IsEdge()
            {
                for (var down = Math.Max(0, y - 1); down <= Math.Min(rows - 1, y + 1); down++)
                for (var across = Math.Max(0, x - 1); across <= Math.Min(columns - 1, x + 1); across++)
                    if (owner[(down * columns) + across] >= 0 != isIn) return true;

                return false;
            }
        }

        return cover;

        static bool IsInside(WaterRegion region, Vector2 at)
        {
            var b = region.Bounds;
            return at.X >= b.X && at.X < b.X + b.Width && at.Y >= b.Y && at.Y < b.Y + b.Height
                   && (region.Outline is not { Count: >= 3 } shape || Shapes.Inside(shape, at.X, at.Y));
        }
    }

    // the field for a scene: its alpha is how much of each texel is water
    private Half[] CoveredField()
    {
        var values = (Half[]) _fieldValues.Clone();
        for (var i = 0; i < _cover.Length; i++) values[(i * 4) + 3] = (Half) _cover[i];
        return values;
    }

    // the heights' pixels under a point of the water (map pixels), stretched if the heights aren't the water's size
    private float HeightAt(SceneHeights heights, float x, float y)
    {
        var sx = Width > 0 ? heights.Width / Width : 1.0f;
        var sy = Height > 0 ? heights.Height / Height : 1.0f;
        return heights.At(x * sx, y * sy);
    }

    // the average height of the pixels a field texel covers, NaN when none of them has one
    private float TexelHeight(SceneHeights heights, int tx, int ty)
    {
        var sum = 0.0f;
        var count = 0;
        for (var y = 0; y < TexelSize; y++)
        {
            for (var x = 0; x < TexelSize; x++)
            {
                var h = HeightAt(heights, (tx * TexelSize) + x + 0.5f, (ty * TexelSize) + y + 0.5f);
                if (float.IsNaN(h)) continue;
                sum += h;
                count++;
            }
        }

        return count == 0 ? float.NaN : sum / count;
    }

    // the floor at a point (map pixels): the ground's own height where there is one, else the regions' floor
    private float BedAt(float x, float y)
    {
        if (_heights is { } heights && HeightAt(heights, x, y) is var h && !float.IsNaN(h)) return h;
        return Sample(_bed, x, y);
    }

    // the heights as a picture the shader reads pixel for pixel: red the height between HeightMin and HeightMin +
    // HeightRange, blue 1 where there is one (no height reads as the top of the range), green the lowest level that still
    // touches the art there, in the same range (0 is any level)
    private CanvasBitmap? HeightBitmap(CanvasDevice device)
    {
        if (_heights is not { } heights) return null;
        if (_heightBitmap is not null && ReferenceEquals(_heightDevice, device)) return _heightBitmap;

        var range = HeightRange;
        var values = new Half[heights.Width * heights.Height * 4];
        var touched = RowsPerUnit > 0 ? TouchedFrom(heights, RowsPerUnit) : null;
        for (var y = 0; y < heights.Height; y++)
        {
            for (var x = 0; x < heights.Width; x++)
            {
                var h = heights[x, y];
                var i = ((y * heights.Width) + x) * 4;
                var none = float.IsNaN(h);
                values[i + 0] = (Half) (none ? 1.0f : Math.Clamp((h - heights.Min) / range, 0, 1));
                values[i + 1] = (Half) (none || touched is null ? 0.0f : Math.Clamp((touched[(y * heights.Width) + x] - heights.Min) / range, 0, 1));
                values[i + 2] = (Half) (none ? 0.0f : 1.0f);
                values[i + 3] = (Half) 1.0f;
            }
        }

        _heightBitmap?.Dispose();
        var pixels = MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
        _heightBitmap = CanvasBitmap.CreateFromBytes(device, pixels, heights.Width, heights.Height, DirectXPixelFormat.R16G16B16A16Float, 96,
            CanvasAlphaMode.Premultiplied);
        _heightDevice = device;
        return _heightBitmap;
    }

    // for every pixel, the lowest level water can be at and still touch the art there. The surface seen at a pixel is over
    // the ground `level * rows` rows further down, so as the level drops that spot moves back from the foot of the art,
    // through the art and out behind it. Lower than that, the pixel only covers water behind the art
    private static float[] TouchedFrom(SceneHeights heights, float rows)
    {
        var width = heights.Width;
        var height = heights.Height;
        var plan = PointLight.TextureOf(heights).Plan(rows);
        var touched = new float[width * height];
        Parallel.For(0, width, x =>
        {
            // the picture row the top of the art on each ground row shows at
            var tops = new float[height];
            for (var row = 0; row < height; row++)
            {
                var tallest = plan[(row * width) + x];
                tops[row] = float.IsNaN(tallest) ? float.MaxValue : row - (tallest * rows);
            }

            // art that reaches the picture's top edge stands on this row there, and what is behind it is off the picture: it
            // counts as going on (a cliff running up into the next map)
            var edge = heights[x, 0];
            var cut = float.IsNaN(edge) ? int.MinValue : (int) MathF.Round(edge * rows) + PlanGap;

            for (var y = 0; y < height; y++)
            {
                var h = heights[x, y];
                if (float.IsNaN(h)) continue;

                // back from the foot of the art while the art there still shows at this pixel or higher. A few empty rows are
                // slopes too steep to show every row, not the back of the art, and ground past the picture's bottom edge
                // isn't known, so the art counts as going on there too
                var foot = (int) MathF.Round(y + (h * rows));
                var lowest = y + (heights.Min * rows);
                var last = Math.Max(Math.Min(foot, height), 0);
                var row = last;
                while (row >= lowest && row >= last - PlanGap && row > cut && row >= 0)
                {
                    if (row < height && tops[row] <= y + 0.5f) last = row;
                    row--;
                }

                touched[(y * width) + x] = row < lowest || (row <= cut && row >= last - PlanGap) ? heights.Min : (last - y) / rows;
            }
        });
        return touched;
    }

    private float HeightRange => _heights is { } heights ? Math.Max(heights.Max - heights.Min, 0.001f) : 1.0f;

    // texels to the nearest dry texel (a two pass chamfer distance, close enough to round)
    private static float[] ShoreDistance(int[] owner, int columns, int rows)
    {
        const float straight = 1.0f;
        const float diagonal = 1.4142f;
        var d = new float[owner.Length];
        for (var i = 0; i < d.Length; i++) d[i] = owner[i] < 0 ? 0 : float.MaxValue / 4;

        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                var i = (y * columns) + x;
                if (d[i] == 0) continue;
                if (x > 0) d[i] = Math.Min(d[i], d[i - 1] + straight);
                if (y > 0)
                {
                    d[i] = Math.Min(d[i], d[i - columns] + straight);
                    if (x > 0) d[i] = Math.Min(d[i], d[i - columns - 1] + diagonal);
                    if (x < columns - 1) d[i] = Math.Min(d[i], d[i - columns + 1] + diagonal);
                }
            }
        }

        for (var y = rows - 1; y >= 0; y--)
        {
            for (var x = columns - 1; x >= 0; x--)
            {
                var i = (y * columns) + x;
                if (d[i] == 0) continue;
                if (x < columns - 1) d[i] = Math.Min(d[i], d[i + 1] + straight);
                if (y < rows - 1)
                {
                    d[i] = Math.Min(d[i], d[i + columns] + straight);
                    if (x < columns - 1) d[i] = Math.Min(d[i], d[i + columns + 1] + diagonal);
                    if (x > 0) d[i] = Math.Min(d[i], d[i + columns - 1] + diagonal);
                }
            }
        }

        // no dry land at all: everywhere is far from the shore
        for (var i = 0; i < d.Length; i++) d[i] = Math.Min(d[i], 10000);
        return d;
    }

    // a box blur over the water texels only (dry texels neither change nor count)
    private static void Soften(float[] values, int[] owner, int columns, int rows, int radius)
    {
        var temp = new float[values.Length];
        for (var pass = 0; pass < 2; pass++)
        {
            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < columns; x++)
                {
                    var i = (y * columns) + x;
                    if (owner[i] < 0)
                    {
                        temp[i] = values[i];
                        continue;
                    }

                    float sum = 0;
                    var n = 0;
                    for (var k = Math.Max(0, x - radius); k <= Math.Min(columns - 1, x + radius); k++)
                    {
                        var j = (y * columns) + k;
                        if (owner[j] < 0) continue;
                        sum += values[j];
                        n++;
                    }

                    temp[i] = sum / n;
                }
            }

            for (var y = 0; y < rows; y++)
            {
                for (var x = 0; x < columns; x++)
                {
                    var i = (y * columns) + x;
                    if (owner[i] < 0) continue;

                    float sum = 0;
                    var n = 0;
                    for (var k = Math.Max(0, y - radius); k <= Math.Min(rows - 1, y + radius); k++)
                    {
                        var j = (k * columns) + x;
                        if (owner[j] < 0) continue;
                        sum += temp[j];
                        n++;
                    }

                    values[i] = sum / n;
                }
            }
        }
    }

    // a field value at a point (map pixels), between the four nearest texels so it changes smoothly
    private float Sample(float[] values, float x, float y)
    {
        if (values.Length == 0) return 0;

        var fx = Math.Clamp((x / TexelSize) - 0.5f, 0, _fieldTexelsX - 1);
        var fy = Math.Clamp((y / TexelSize) - 0.5f, 0, _fieldTexelsY - 1);
        var x0 = (int) fx;
        var y0 = (int) fy;
        var x1 = Math.Min(x0 + 1, _fieldTexelsX - 1);
        var y1 = Math.Min(y0 + 1, _fieldTexelsY - 1);
        var tx = fx - x0;
        var ty = fy - y0;
        var top = Lerp(values[(y0 * _fieldTexelsX) + x0], values[(y0 * _fieldTexelsX) + x1], tx);
        var bottom = Lerp(values[(y1 * _fieldTexelsX) + x0], values[(y1 * _fieldTexelsX) + x1], tx);
        return Lerp(top, bottom, ty);
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - (2 * t));
    }

    #endregion

    #region Types

    // one splash: where, how big, when it started on the canvas' clock (NaN until it's first drawn) and its drops
    private sealed class ChopState
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Strength { get; set; }
        public long Touched { get; set; }
    }

    private sealed class ContactState
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public long Touched { get; set; }
        public float LastX { get; set; }
        public float LastY { get; set; }
        public double LastSeconds { get; set; } = double.NaN;
        public Vector2 Velocity { get; set; }
    }

    private sealed class SplashState(float x, float y, float size, Vector2 drift)
    {
        public Vector2 Drift => drift;

        public float X => x;

        public float Y => y;

        public float Size => size;

        public double Start { get; set; } = double.NaN;

        // whether it draws rings (off when it made real waves instead)
        public bool Rings { get; init; } = true;

        // seconds its rings last (the shader's ring life)
        public float Life => 1.1f + (0.7f * size);

        public float DropLife { get; set; }

        public List<SplashDrop> Drops { get; } = [];
    }

    // a drop thrown out of a splash: how fast it goes out across the map and up, map pixels a second
    private sealed record SplashDrop(float OutX, float OutY, float Up, float Radius)
    {
        public const float Gravity = 330.0f;

        public Vector2 Out => new(OutX, OutY);
    }

    #endregion
}
