using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// A light made from code (a torch, a lamp, a campfire, a glowing crystal), with no picture to paint. Put it in the
/// canvas' Sprites with a <see cref="LightMap"/>: it pushes the darkness back like a light picture does, and adds a
/// little of itself over the scene as a glow where it sits in the list. Without a light map it's added straight onto the
/// scene.
///
/// X and Y are the map art's top left corner on the canvas and ScaleX and ScaleY how big a map pixel is, the same as
/// the art's. <see cref="GroundX"/> and <see cref="GroundY"/> are the spot on the ground the light stands over, in map
/// pixels from the art's top left, and <see cref="Elevation"/> how high above that ground it is.
///
/// Give it the art's <see cref="Heights"/> and it lights the world in 3D: it reaches across the ground and up and down
/// (a plateau far above a campfire gets little of it), and anything standing between a pixel and the light (a cliff, a
/// wall, a boulder) throws that pixel into shadow, so the light stops at walls. Without heights it's a soft circle on
/// flat ground.
/// </summary>
public class PointLight : PictureBox
{
    #region Constants

    private const string ShaderResource = "MercuryLibrary.Shaders.PointLight.bin";

    // something must stand this much above the line to the light before it blocks it, and this much more to block it
    // fully (units of height), so a pixel never shadows itself and the shadow's edge isn't jagged
    private const float ShadowBias = 0.03f;
    private const float ShadowSoftness = 0.08f;

    // and softer by this much for every map pixel between what casts a shadow and where it falls
    private const float ShadowSpread = 0.006f;

    // a wall's shadow edge is tested this far either side of the line (map pixels), wider by this much per pixel from the
    // wall, and the dark part pushed out a little past the hard edge (the shader has the same)
    private const float ShadowEdge = 1.5f;
    private const float ShadowEdgeSpread = 0.06f;
    private const float ShadowWiden = 1.35f;

    // the soft edge of a cone, in cosine
    private const float ConeSoftness = 0.08f;

    // how far the heights are blurred before lighting (map pixels), so a sudden jump in the art doesn't draw a hard line
    private const float Smoothing = 8.0f;

    #endregion

    #region Fields

    private static readonly ConditionalWeakTable<SceneHeights, HeightTexture> Textures = [];
    private static byte[]? _shaderCode;

    #endregion

    #region Properties

    // the spot on the ground the light stands over (map pixels from the art's top left)
    public float GroundX
    {
        get;
        set => SetField(ref field, value);
    }

    public float GroundY
    {
        get;
        set => SetField(ref field, value);
    }

    // how high above the ground it is, in units of height (a torch on a wall about a third of a 5 m level)
    public float Elevation
    {
        get;
        set => SetField(ref field, value);
    } = 0.3f;

    // how far it reaches, in map pixels
    public float Radius
    {
        get;
        set => SetField(ref field, value);
    } = 240.0f;

    public Color Color
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 255, 190, 120);

    // 1 lifts the darkness fully at the light; over 1 floods more of its reach
    public float Intensity
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // how much of its reach is its soft edge, 0 (a hard edge) to 1 (fading all the way from the middle)
    public float Softness
    {
        get;
        set => SetField(ref field, value);
    } = 0.8f;

    // how much it flickers, 0 (steady) to 1 (a guttering flame), and how fast
    public float Flicker
    {
        get;
        set => SetField(ref field, value);
    }

    public float FlickerSpeed
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // lights with different seeds flicker out of step
    public int Seed
    {
        get;
        set => SetField(ref field, value);
    }

    // with heights, how much the way each surface faces matters: 1 lights a wall facing the light fully and one turned
    // away dimly, 0 lights every surface the same (worked out from the heights, nothing more to make)
    public float Facing
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // softens the turn from lit to unlit, so a surface side-on to the light still gets some (0 hard, 1 very soft)
    public float FacingWrap
    {
        get;
        set => SetField(ref field, value);
    } = 0.35f;

    // with heights, anything standing in the way throws a shadow
    public bool CastsShadows
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // how wide it shines in degrees (360 all round, less for a lantern's beam), and which way: 0 east, 90 south
    public float ConeWidth
    {
        get;
        set => SetField(ref field, value);
    } = 360.0f;

    public float ConeDirection
    {
        get;
        set => SetField(ref field, value);
    } = 90.0f;

    // the art's heights, lined up with it pixel for pixel; none lights flat ground
    public SceneHeights? Heights
    {
        get;
        set => SetField(ref field, value);
    }

    // map rows one unit of height lifts a surface up the screen (the same as a SceneDepth's)
    public float RowsPerUnit
    {
        get;
        set => SetField(ref field, value);
    } = 185.0f;

    #endregion

    #region Methods

    /// <summary>
    /// Where the light shows on the art (map pixels): over its spot on the ground, lifted by its elevation.
    /// </summary>
    public Vector2 ShownAt => Heights is null ? new Vector2(GroundX, GroundY) : new Vector2(GroundX, GroundY - (Elevation * RowsPerUnit));

    /// <summary>
    /// How much of the light reaches a point of the art, 0 to 1, worked out on the CPU the same way the light is drawn: its
    /// falloff, its cone and (with heights and <see cref="CastsShadows"/>) whether anything stands between. The point is
    /// where it shows on the art (map pixels) and how high it is (units). Brightness, flicker and colour aren't in it. Use
    /// it to see whether a character is in the light, such as to give them a shadow from it.
    /// </summary>
    public float ReachAt(Vector2 shownAt, float height)
    {
        var radius = Math.Max(Radius, 1.0f);
        var heights = Heights;
        var rows = heights is null ? 0.0f : RowsPerUnit;
        var lightHeight = 0.0f;
        if (heights is not null)
        {
            var ground = heights.At(GroundX, GroundY);
            lightHeight = (float.IsNaN(ground) ? 0.0f : ground) + Elevation;
        }
        else
        {
            height = 0.0f;
        }

        var center = ShownAt;
        var pixel = new Vector3(shownAt.X, shownAt.Y + (height * rows), height * rows);
        var light = new Vector3(center.X, center.Y + (lightHeight * rows), lightHeight * rows);
        var apart = pixel - light;
        var t = apart.Length() / radius;
        if (t >= 1.0f) return 0.0f;

        var soft = Math.Max(Math.Clamp(Softness, 0.0f, 1.0f), 0.01f);
        var edge = 1.0f - SmoothStep(1.0f - soft, 1.0f, t);
        var amount = edge * (1.0f - (0.35f * t));

        if (ConeWidth < 360.0f)
        {
            var flat = new Vector2(apart.X, apart.Y);
            var across = flat.Length();
            var direction = ConeDirection * MathF.PI / 180.0f;
            var facing = across > 0.5f ? Vector2.Dot(flat / across, new Vector2(MathF.Cos(direction), MathF.Sin(direction))) : 1.0f;
            var coneCos = MathF.Cos(Math.Clamp(ConeWidth, 1.0f, 359.0f) * MathF.PI / 360.0f);
            amount *= SmoothStep(coneCos - ConeSoftness, coneCos + ConeSoftness, facing);
        }

        if (heights is null || !CastsShadows || amount <= 0.0f) return amount;

        // walk the line to the light across the floor plan, as the shader does
        var plan = Textures.GetValue(heights, x => new HeightTexture(x)).Plan(rows);
        var from = new Vector2(pixel.X, pixel.Y);
        var toLight = new Vector2(light.X, light.Y) - from;
        var span = toLight.Length();
        var steps = (int) Math.Clamp(span / 1.5f, 1.0f, 128.0f);
        var side = span > 0.001f ? new Vector2(-toLight.Y, toLight.X) / span : Vector2.Zero;
        var lit = 1.0f;
        for (var i = 1; i < steps; i++)
        {
            var s = (float) i / steps;
            if (span * s < 3.0f) continue;
            if (span * (1.0f - s) < 3.0f) break;

            // tested a little either side of the line, wider further from what casts it, as the shader does
            var onLine = height + ((lightHeight - height) * s);
            var softness = ShadowSoftness + (ShadowSpread * span * s);
            var spread = ShadowEdge + (ShadowEdgeSpread * span * s);
            var blocked = 0.0f;
            for (var k = -2; k <= 2; k++)
            {
                var at = from + (toLight * s) + (side * (spread * k * 0.5f));
                var px = (int) MathF.Floor(at.X);
                var py = (int) MathF.Floor(at.Y);
                if (px < 0 || py < 0 || px >= heights.Width || py >= heights.Height) continue;
                var there = plan[(py * heights.Width) + px];
                if (float.IsNaN(there)) continue;
                blocked += Math.Clamp((there - onLine - ShadowBias) / Math.Max(softness, 0.0001f), 0.0f, 1.0f);
            }

            lit = Math.Min(lit, 1.0f - Math.Clamp(blocked / 5.0f * ShadowWiden, 0.0f, 1.0f));
            if (lit <= 0.0f) break;
        }

        return amount * lit;
    }

    /// <summary>
    /// How bright it is at a moment on the canvas clock, with its flicker, 0 to its Intensity.
    /// </summary>
    public float BrightnessAt(double seconds)
    {
        if (Flicker <= 0.0f) return Intensity;

        // three waves out of step make a flame's unsteady breathing, never a regular pulse
        var t = (seconds * Math.Max(FlickerSpeed, 0.0f)) + (Seed * 7.31);
        var wave = (Math.Sin(t * 7.3) * 0.5) + (Math.Sin((t * 13.1) + 1.7) * 0.3) + (Math.Sin((t * 23.7) + 4.1) * 0.2);
        var dip = Math.Clamp(Flicker, 0.0f, 1.0f) * 0.35f * (float) ((wave + 1.0) * 0.5);
        return Intensity * (1.0f - dip);
    }

    // adds the light onto the target (the light map's light picture, or the scene) at a share of its brightness
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget target, double seconds, float share = 1.0f)
    {
        var radius = Math.Max(Radius, 1.0f);
        var strength = BrightnessAt(seconds) * Opacity * share;
        if (strength <= 0.0f) return;

        var heights = Heights;
        var shown = ShownAt;
        var lightHeight = 0.0f;
        if (heights is not null)
        {
            var ground = heights.At(GroundX, GroundY);
            lightHeight = (float.IsNaN(ground) ? 0.0f : ground) + Elevation;
        }

        // a box round the light in map pixels, worked out pixel for pixel, then laid on the target at the art's scale. A
        // surface higher than the light shows further up the screen than its spot on the ground, and a lower one further
        // down, so the box reaches up and down by the art's heights as well as the light's reach
        var above = heights is null ? 0.0f : Math.Max(0.0f, heights.Max - lightHeight) * RowsPerUnit;
        var below = heights is null ? 0.0f : Math.Max(0.0f, lightHeight - heights.Min) * RowsPerUnit;
        var left = (int) MathF.Floor(shown.X - radius);
        var top = (int) MathF.Floor(shown.Y - radius - above);
        var width = (int) MathF.Ceiling(radius * 2.0f) + 2;
        var height = (int) MathF.Ceiling((radius * 2.0f) + above + below) + 2;

        // never past the art itself, when there is art to light
        if (heights is not null)
        {
            var right = Math.Min(left + width, heights.Width);
            var bottom = Math.Min(top + height, heights.Height);
            left = Math.Max(left, 0);
            top = Math.Max(top, 0);
            width = right - left;
            height = bottom - top;
            if (width <= 0 || height <= 0) return;
        }

        // nothing of it shows
        var scaleX = ScaleX <= 0 ? 1.0f : ScaleX;
        var scaleY = ScaleY <= 0 ? 1.0f : ScaleY;
        if (X + ((left + width) * scaleX) < 0 || Y + ((top + height) * scaleY) < 0 || X + (left * scaleX) > target.Size.Width || Y + (top * scaleY) > target.Size.Height) return;

        var size = Math.Max(width, height) + (int) MathF.Ceiling(heights is null ? 0.0f : (heights.Max - heights.Min) * RowsPerUnit);
        var pictures = LightPictures.Take(sender.Device, width, height, ShaderCode());
        try
        {
            Draw(pictures, target, heights, new Rect(left, top, width, height), size, shown, lightHeight, radius, strength);
        }
        finally
        {
            pictures.Effect.Source1 = null;
            pictures.Effect.Source2 = null;
            pictures.GiveBack();
        }
    }

    // the light within a box of map pixels, onto the target. The pictures can be larger than the box
    private void Draw(LightPictures pictures, CanvasRenderTarget target, SceneHeights? heights, Rect box, int size, Vector2 shown, float lightHeight, float radius, float strength)
    {
        var (left, top) = ((int) box.X, (int) box.Y);
        var inside = new Rect(0, 0, box.Width, box.Height);
        var (field, planField) = (pictures.Field, pictures.PlanField);
        var textures = heights is null ? null : Textures.GetValue(heights, x => new HeightTexture(x));
        foreach (var (onto, picture) in new[] { (field, textures?.Bitmap(target.Device)), (planField, textures?.PlanBitmap(target.Device, RowsPerUnit)) })
        {
            using var ds = onto.CreateDrawingSession();
            ds.Clear(new Vector4(0, 0, 0, 0));
            if (picture is null || heights is null) continue;
            ds.Blend = CanvasBlend.Copy;
            ds.DrawImage(picture, inside, box, 1.0f,
                CanvasImageInterpolation.NearestNeighbor);
        }

        var effect = pictures.Effect;
        effect.Source1 = field;
        effect.Source1Mapping = SamplerCoordinateMapping.Offset;
        effect.Source1Interpolation = CanvasImageInterpolation.NearestNeighbor;
        effect.Source2 = planField;
        effect.Source2Mapping = SamplerCoordinateMapping.Offset;
        effect.Source2Interpolation = CanvasImageInterpolation.NearestNeighbor;
        effect.MaxSamplerOffset = size;

        var p = effect.Properties;
        p["Center"] = new Vector2(shown.X - left, shown.Y - top);
        p["LightHeight"] = lightHeight;
        p["Radius"] = radius;
        p["Softness"] = Math.Clamp(Softness, 0.0f, 1.0f);
        p["Color"] = new Vector4(Color.R / 255.0f * strength, Color.G / 255.0f * strength, Color.B / 255.0f * strength, Math.Min(strength, 1.0f));
        p["RowsPerUnit"] = heights is null ? 0.0f : RowsPerUnit;
        p["Shadows"] = heights is not null && CastsShadows ? 1.0f : 0.0f;
        var direction = ConeDirection * MathF.PI / 180.0f;
        p["ConeDirection"] = new Vector2(MathF.Cos(direction), MathF.Sin(direction));
        p["ConeCos"] = ConeWidth >= 360.0f ? -2.0f : MathF.Cos(Math.Clamp(ConeWidth, 1.0f, 359.0f) * MathF.PI / 360.0f);
        p["ConeSoftness"] = ConeSoftness;
        p["ShadowBias"] = ShadowBias;
        p["ShadowSoftness"] = ShadowSoftness;
        p["ShadowSpread"] = ShadowSpread;
        p["Facing"] = heights is null ? 0.0f : Math.Clamp(Facing, 0.0f, 1.0f);
        p["FacingWrap"] = Math.Max(FacingWrap, 0.0f);

        // exactly as large as the box: a larger one would let its edge fade when it's laid on the target
        using var light = new CanvasRenderTarget(target.Device, (float) box.Width, (float) box.Height, 96);
        using (var ds = light.CreateDrawingSession())
        {
            ds.Clear(Colors.Transparent);
            ds.DrawImage(effect);
        }

        var (scaleX, scaleY) = (ScaleX <= 0 ? 1.0f : ScaleX, ScaleY <= 0 ? 1.0f : ScaleY);
        using var lit = target.CreateDrawingSession();
        lit.Blend = CanvasBlend.Add;
        lit.DrawImage(light, new Rect(X + (left * scaleX), Y + (top * scaleY), box.Width * scaleX, box.Height * scaleY), inside, 1.0f, CanvasImageInterpolation.Linear);
    }

    private static float SmoothStep(float from, float to, float x)
    {
        var t = Math.Clamp((x - from) / Math.Max(to - from, 0.0001f), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    // the heights' pictures for the shaders (blurred heights, floor plan), shared with SunShadow
    internal static HeightTexture TextureOf(SceneHeights heights) => Textures.GetValue(heights, x => new HeightTexture(x));

    private static byte[] ShaderCode()
    {
        if (_shaderCode is not null) return _shaderCode;

        using var stream = typeof(PointLight).Assembly.GetManifestResourceStream(ShaderResource)
                           ?? throw new InvalidOperationException($"The light shader {ShaderResource} isn't in the library.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return _shaderCode = memory.ToArray();
    }

    #endregion

    #region Types

    // the heights as a picture the shader reads, made once per device and shared by every light on the same heights.
    // Rendered art jumps a whole level from one pixel to the next where a rock overhangs or a wall top meets the ground
    // behind it, and lighting those jumps as they are draws a hard line across the light. So the heights are blurred
    // first: red is the height times how much of the neighbourhood has one, green is how much has one, and the shader
    // divides the two back out
    internal sealed class HeightTexture(SceneHeights heights)
    {
        private readonly Lock _lock = new();
        private readonly Dictionary<float, float[]> _plans = [];
        private readonly Dictionary<float, CanvasRenderTarget> _planBitmaps = [];
        private CanvasRenderTarget? _bitmap;
        private CanvasDevice? _device;
        private CanvasDevice? _planDevice;

        // the floor plan for an art scale: for every spot on the ground, the tallest art standing on it (NaN for none).
        // A pixel showing height h at row y stands on the ground at row y + h * rows
        public float[] Plan(float rows)
        {
            lock (_lock)
            {
                if (_plans.TryGetValue(rows, out var made)) return made;

                var plan = new float[heights.Width * heights.Height];
                Array.Fill(plan, float.NaN);
                for (var y = 0; y < heights.Height; y++)
                {
                    for (var x = 0; x < heights.Width; x++)
                    {
                        var h = heights[x, y];
                        if (float.IsNaN(h)) continue;
                        var g = (int) MathF.Round(y + (h * rows));
                        if (g < 0 || g >= heights.Height) continue;
                        var i = (g * heights.Width) + x;
                        if (float.IsNaN(plan[i]) || h > plan[i]) plan[i] = h;
                    }
                }

                _plans[rows] = plan;
                return plan;
            }
        }

        // the floor plan as a picture the shader reads, not blurred: red the tallest art on each ground spot, green 1 where
        // there is some, blue the art's own height at that pixel (-1000 for none), so the shader knows exactly where each
        // pixel stands
        public CanvasBitmap PlanBitmap(CanvasDevice device, float rows)
        {
            var plan = Plan(rows);
            lock (_lock)
            {
                if (!ReferenceEquals(_planDevice, device))
                {
                    foreach (var old in _planBitmaps.Values) old.Dispose();
                    _planBitmaps.Clear();
                    _planDevice = device;
                }

                if (_planBitmaps.TryGetValue(rows, out var made)) return made;

                var values = new float[heights.Width * heights.Height * 4];
                for (var i = 0; i < plan.Length; i++)
                {
                    var none = float.IsNaN(plan[i]);
                    values[(i * 4)] = none ? 0.0f : plan[i];
                    values[(i * 4) + 1] = none ? 0.0f : 1.0f;
                    var own = heights[i % heights.Width, i / heights.Width];
                    values[(i * 4) + 2] = float.IsNaN(own) ? -1000.0f : own;
                    values[(i * 4) + 3] = 1.0f;
                }

                var pixels = MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
                using var raw = CanvasBitmap.CreateFromBytes(device, pixels, heights.Width, heights.Height, DirectXPixelFormat.R32G32B32A32Float, 96,
                    CanvasAlphaMode.Premultiplied);
                var bitmap = new CanvasRenderTarget(device, heights.Width, heights.Height, 96, DirectXPixelFormat.R32G32B32A32Float, CanvasAlphaMode.Premultiplied);
                using (var ds = bitmap.CreateDrawingSession())
                {
                    ds.Clear(new Vector4(0, 0, 0, 0));
                    ds.Blend = CanvasBlend.Copy;
                    ds.DrawImage(raw);
                }

                _planBitmaps[rows] = bitmap;
                return bitmap;
            }
        }

        public CanvasBitmap Bitmap(CanvasDevice device)
        {
            lock (_lock)
            {
                if (_bitmap is not null && ReferenceEquals(_device, device)) return _bitmap;

                var values = new float[heights.Width * heights.Height * 4];
                for (var y = 0; y < heights.Height; y++)
                {
                    for (var x = 0; x < heights.Width; x++)
                    {
                        var h = heights[x, y];
                        var i = ((y * heights.Width) + x) * 4;
                        var none = float.IsNaN(h);
                        values[i] = none ? 0.0f : h;
                        values[i + 1] = none ? 0.0f : 1.0f;
                        values[i + 3] = 1.0f;
                    }
                }

                _bitmap?.Dispose();
                var pixels = MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
                using var raw = CanvasBitmap.CreateFromBytes(device, pixels, heights.Width, heights.Height, DirectXPixelFormat.R32G32B32A32Float, 96,
                    CanvasAlphaMode.Premultiplied);
                using var blur = new GaussianBlurEffect
                {
                    Source = raw,
                    BlurAmount = Smoothing,
                    BorderMode = EffectBorderMode.Hard,
                    Optimization = EffectOptimization.Quality,
                    BufferPrecision = CanvasBufferPrecision.Precision32Float
                };
                _bitmap = new CanvasRenderTarget(device, heights.Width, heights.Height, 96, DirectXPixelFormat.R32G32B32A32Float, CanvasAlphaMode.Premultiplied);
                using (var ds = _bitmap.CreateDrawingSession())
                {
                    ds.Clear(new Vector4(0, 0, 0, 0));
                    ds.Blend = CanvasBlend.Copy;
                    ds.DrawImage(blur);
                }

                _device = device;
                return _bitmap;
            }
        }
    }

    #endregion
}
