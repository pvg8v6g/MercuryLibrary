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
public sealed record WaterRegion(Rect Bounds, float Floor, float Bank, Vector2 Flow, float Shore = 32.0f);

/// <summary>
/// Water drawn from code. Put it in the canvas' Sprites like any picture, after the floor it covers (an underlayment
/// picture, underwater props) and before the ground with the hole the water shows through: it's drawn over everything
/// before it in the list.
///
/// Give it regions (see <see cref="WaterRegion"/>) and a Level. Wherever the level is above the floor there's water, as
/// deep as the difference, so raising or lowering Level fills or drains it, and changing Level a little every update
/// lets the player watch the water go down. Ground the water has just left stays wet and dries over a few seconds.
/// The look comes from Style: the floor shows through tinted, brighter in the shallows and darker in the deep, bent by
/// the swell, with ripples of light on the floor of the shallows; rivers carry their glints downstream.
///
/// Froth along the waterline has to lap over the sand, so it's drawn by a second picture, FoamLayer: put it in the
/// Sprites after the ground. Ripples and foam are both optional (ShowRipples, ShowFoam). Both place themselves from the
/// water's depth, so they follow the waterline and the shallows as the level changes.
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

    #endregion

    #region Fields

    private static byte[]? _shaderCode;

    private readonly Lock _lock = new();
    private IReadOnlyList<WaterRegion> _regions = [];
    private CanvasBitmap? _field;
    private CanvasDevice? _fieldDevice;
    private bool _fieldDirty = true;
    private int _fieldTexelsX;
    private int _fieldTexelsY;
    private float _bedMin;
    private float _bedRange = 1.0f;
    private float _maxFlow = 1.0f;
    private PixelShaderEffect? _effect;
    private double _lastSeconds = -1.0;
    private float _wetLevel = float.NaN;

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

    // the height of the water's surface, in the regions' units
    public float Level
    {
        get;
        set => SetField(ref field, value);
    }

    // ground below this is wet. It follows Level up straight away and falls after it at DryRate, so ground the water has
    // left dries from the top down
    public float WetLevel => float.IsNaN(_wetLevel) ? Level : _wetLevel;

    // how fast wet ground dries, heights a second
    public float DryRate
    {
        get;
        set => SetField(ref field, value);
    } = 0.04f;

    public WaterStyle Style
    {
        get;
        set => SetField(ref field, value);
    } = WaterStyle.Sea;

    // the ripples of light on the floor of the shallows
    public bool ShowRipples
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // the froth along the waterline (drawn by FoamLayer, which has to be in the Sprites after the ground)
    public bool ShowFoam
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // the picture that draws this water's foam: put it in the Sprites after the ground the foam laps over
    public WaterFoam FoamLayer { get; }

    public Water()
    {
        FoamLayer = new WaterFoam(this);
    }

    #endregion

    #region Methods

    // all the ground dry at once, for a map just loaded or a level set without the player watching
    public void DryOut() => _wetLevel = float.NaN;

    #endregion

    #region Drawing

    // draws the water over the scene inside its area
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, double seconds)
    {
        lock (_lock)
        {
            UpdateWet(seconds);
            DrawStage(sender, scene, seconds, 0);
        }
    }

    // draws the foam along the waterline over the scene (the ground by now)
    internal void DrawFoam(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, double seconds)
    {
        if (!ShowFoam || Style.FoamStrength <= 0) return;

        lock (_lock)
        {
            DrawStage(sender, scene, seconds, 1);
        }
    }

    // one stage of the shader over the water's part of the scene: 0 the water, 1 the foam
    private void DrawStage(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, double seconds, int stage)
    {
        {
            if (_regions.Count == 0 || Width <= 0 || Height <= 0 || ScaleX <= 0 || ScaleY <= 0) return;

            var screen = new Rect(0, 0, scene.Size.Width, scene.Size.Height);
            var full = new Rect(X, Y, Width * ScaleX, Height * ScaleY);
            var area = full;
            area.Intersect(screen);
            if (area.IsEmpty || area.Width < 1 || area.Height < 1) return;

            var field = Field(scene.Device);
            if (field is null) return;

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

            // the scene's edge stretched outward, so the wobble at the edge of the screen doesn't pull in emptiness
            using var border = new BorderEffect { Source = scene, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
            var dpiScale = scene.Dpi / 96.0f;
            var pixelScale = ScaleX * dpiScale;
            var style = Style;
            var effect = _effect ??= new PixelShaderEffect(ShaderCode());
            effect.Source1 = border;
            effect.Source1Mapping = SamplerCoordinateMapping.Offset;
            effect.Source1Interpolation = CanvasImageInterpolation.Linear;
            // the wobble pulls the floor this far, and the foam measures the shore's slope 8 map pixels each way
            effect.MaxSamplerOffset = (int) MathF.Ceiling(Math.Max(style.Wobble * 1.5f * 1.42f, 8.0f) * pixelScale) + 2;
            effect.Source2 = fieldTarget;
            effect.Source2Mapping = SamplerCoordinateMapping.Offset;
            effect.Source2Interpolation = CanvasImageInterpolation.Linear;
            SetProperties(effect, style, seconds, dpiScale, pixelScale);
            effect.Properties["Stage"] = (float) stage;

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
            }
        }
    }

    private void SetProperties(PixelShaderEffect effect, WaterStyle style, double seconds, float dpiScale, float pixelScale)
    {
        var p = effect.Properties;

        // kept within a long repeat, so the clock's numbers stay small however long the game runs
        p["Time"] = (float) (seconds % 3000.0);
        p["Level"] = Level;
        p["WetLevel"] = WetLevel;
        p["BedMin"] = _bedMin;
        p["BedRange"] = _bedRange;
        p["MaxFlow"] = _maxFlow;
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
        p["FoamColor"] = style.FoamColor;
        p["FoamStrength"] = style.FoamStrength;
        p["FoamWidth"] = style.FoamWidth;
        p["FoamReach"] = style.FoamReach;
        p["RapidsSpeed"] = style.RapidsSpeed;
        p["WetDarkness"] = style.WetDarkness;
        p["EdgeSoftness"] = style.EdgeSoftness;
    }

    // the wet line follows the level up at once and falls after it slowly
    private void UpdateWet(double seconds)
    {
        var elapsed = _lastSeconds < 0 ? 0 : Math.Max(0, seconds - _lastSeconds);
        _lastSeconds = seconds;
        _wetLevel = Math.Max(Level, WetLevel - (float) (DryRate * elapsed));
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
        if (!_fieldDirty && _field is not null && ReferenceEquals(_fieldDevice, device)) return _field;

        _field?.Dispose();
        _field = null;
        var (pixels, columns, rows) = BuildField();
        if (columns == 0) return null;

        _field = CanvasBitmap.CreateFromBytes(device, pixels, columns, rows, DirectXPixelFormat.R16G16B16A16Float, 96, CanvasAlphaMode.Premultiplied);
        _fieldDevice = device;
        _fieldDirty = false;
        return _field;
    }

    private (byte[] Pixels, int Columns, int Rows) BuildField()
    {
        var columns = (int) Math.Ceiling(Width / TexelSize);
        var rows = (int) Math.Ceiling(Height / TexelSize);
        _fieldTexelsX = columns;
        _fieldTexelsY = rows;
        if (columns <= 0 || rows <= 0 || _regions.Count == 0) return ([], 0, 0);

        var count = columns * rows;

        // which region each texel belongs to (the last one listed wins where they overlap), -1 is dry land
        var owner = new int[count];
        Array.Fill(owner, -1);
        for (var r = 0; r < _regions.Count; r++)
        {
            var b = _regions[r].Bounds;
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
                    if (cx >= b.X && cx < b.X + b.Width) owner[(y * columns) + x] = r;
                }
            }
        }

        // how far each water texel is from dry land, so the floor slopes up into the shore. The map's edge isn't a
        // shore: a river carries on past it
        var distance = ShoreDistance(owner, columns, rows);

        var dry = _regions.Max(x => Math.Max(x.Bank, x.Floor)) + 1.0f;
        var bed = new float[count];
        var flowX = new float[count];
        var flowY = new float[count];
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
        }

        // smoothed among the water texels, so neighbouring regions run into each other without a seam
        Soften(bed, owner, columns, rows, 2);
        Soften(flowX, owner, columns, rows, 12);
        Soften(flowY, owner, columns, rows, 12);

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

        return (MemoryMarshal.AsBytes(values.AsSpan()).ToArray(), columns, rows);
    }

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

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - (2 * t));
    }

    #endregion
}

/// <summary>
/// The froth along a <see cref="Water"/>'s waterline. It comes with the water (Water.FoamLayer): put it in the canvas'
/// Sprites after the ground, so the foam laps over the sand. It draws nothing when the water's ShowFoam is off.
/// </summary>
public class WaterFoam : PictureBox
{
    internal WaterFoam(Water water)
    {
        Water = water;
    }

    public Water Water { get; }
}
