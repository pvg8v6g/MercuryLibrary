using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// The shadows map art throws from the sun (or the moon), worked out from its <see cref="Heights"/>: cliffs, walls,
/// buildings, rocks and pillars shade the ground and anything lower behind them, the way they really stand. Turn
/// <see cref="Direction"/> and <see cref="Length"/> with the clock and the shadows swing round and lengthen toward dusk.
/// It replaces a painted shadow layer.
///
/// Put it in the canvas' Sprites just after the map art it shades (and before the characters, who have their own
/// <see cref="CharacterShadow"/>). X and Y are the art's top left corner on the canvas and ScaleX and ScaleY how big a map
/// pixel is, the same as the art's. Opacity is how dark a full shadow is.
///
/// Direction and Length mean the same as a <see cref="ShadowCast"/>'s, so the art's shadows and the characters' agree:
/// Direction is the way the shadows fall in degrees (0 east, 90 south) and Length how long a shadow is for the height of
/// what throws it (1 is as long as it is tall). The shadows are worked out again only when one of them changes, so a
/// clock that turns them slowly costs little.
/// </summary>
public class SunShadow : PictureBox
{
    #region Constants

    private const string ShaderResource = "MercuryLibrary.Shaders.SunShadow.bin";

    #endregion

    #region Fields

    private static byte[]? _shaderCode;
    private readonly Lock _lock = new();
    private PixelShaderEffect? _effect;
    private CanvasRenderTarget? _made;
    private CanvasDevice? _madeOn;
    private (SceneHeights? Heights, float Direction, float Length, float Rows, Color Color) _madeFor;

    #endregion

    #region Properties

    // the art's heights: without them there are no shadows
    public SceneHeights? Heights
    {
        get;
        set => SetField(ref field, value);
    }

    // how many map pixels up the screen one unit of height shows, the art's scale (the same as SceneDepth's)
    public float RowsPerUnit
    {
        get;
        set => SetField(ref field, value);
    } = 100.0f;

    // the way the shadows fall, in degrees: 0 east, 90 south, 180 west, 270 north
    public float Direction
    {
        get;
        set => SetField(ref field, value);
    } = 90.0f;

    // how long a shadow is for the height of what throws it: 1 is as long as it is tall, 0 is none (the sun overhead)
    public float Length
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // the colour of a full shadow
    public Color Color
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 8, 10, 20);

    // how far the direction must turn (degrees) before the shadows are worked out again (the length, 1% of itself).
    // Smaller follows a running clock more smoothly and costs more
    public float Redraw
    {
        get;
        set => SetField(ref field, value);
    } = 0.25f;

    #endregion

    #region Methods

    /// <summary>
    /// How much of the sun is blocked at a spot, 0 (in the sun) to 1 (in full shadow), worked out on the CPU the same way
    /// the shadows are drawn. The spot is on the ground (map pixels from the art's top left) and how high above the art's
    /// zero it is (units), such as a character's chest. Use it to dim a character standing in a cliff's shadow, or to take
    /// away their own sun shadow there.
    /// </summary>
    public float ShadeAt(Vector2 ground, float height)
    {
        var heights = Heights;
        if (heights is null || Length <= 0.0f || RowsPerUnit <= 0.0f) return 0.0f;

        var rise = 1.0f / (Length * RowsPerUnit);
        var reach = (heights.Max - height) / rise;
        if (reach < 2.0f) return 0.0f;

        var plan = PointLight.TextureOf(heights).Plan(RowsPerUnit);
        var angle = Direction * MathF.PI / 180.0f;
        var toSun = -new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var side = new Vector2(-toSun.Y, toSun.X);
        var steps = (int) Math.Clamp(reach / 1.5f, 1.0f, 128.0f);
        var shade = 0.0f;
        for (var i = 1; i <= steps; i++)
        {
            var along = reach * i / steps;
            if (along < 2.0f) continue;

            var onLine = height + (along * rise);
            var spread = 1.0f + (0.025f * along);
            var blocked = 0.0f;
            for (var k = -2; k <= 2; k++)
            {
                var at = ground + (toSun * along) + (side * (spread * k * 0.5f));
                var px = (int) MathF.Floor(at.X);
                var py = (int) MathF.Floor(at.Y);
                if (px < 0 || py < 0 || px >= heights.Width || py >= heights.Height) continue;
                var there = plan[(py * heights.Width) + px];
                if (float.IsNaN(there)) continue;
                blocked += Math.Clamp((there - onLine - 0.02f) / 0.06f, 0.0f, 1.0f);
            }

            shade = Math.Max(shade, Math.Clamp(blocked / 5.0f * 1.3f, 0.0f, 1.0f));
            if (shade >= 1.0f) break;
        }

        return shade;
    }

    // lays the shadows over the scene, working them out again first when the sun has moved enough
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget target)
    {
        var heights = Heights;
        if (heights is null || Opacity <= 0.0f || Length <= 0.0f) return;

        var shadows = Shadows(target.Device, heights);
        if (shadows is null) return;

        var scaleX = ScaleX <= 0 ? 1.0f : ScaleX;
        var scaleY = ScaleY <= 0 ? 1.0f : ScaleY;
        using var ds = target.CreateDrawingSession();
        ds.DrawImage(shadows, new Rect(X, Y, heights.Width * scaleX, heights.Height * scaleY), new Rect(0, 0, heights.Width, heights.Height),
            Math.Clamp(Opacity, 0.0f, 1.0f), CanvasImageInterpolation.Linear);
    }

    #endregion

    #region Private Methods

    private CanvasRenderTarget? Shadows(CanvasDevice device, SceneHeights heights)
    {
        lock (_lock)
        {
            var last = _madeFor;
            var moved = _made is null || !ReferenceEquals(_madeOn, device) || !ReferenceEquals(last.Heights, heights) || last.Rows != RowsPerUnit ||
                        last.Color != Color || Math.Abs(Turn(Direction - last.Direction)) >= Redraw ||
                        Math.Abs(Length - last.Length) >= Math.Max(last.Length, 0.01f) * 0.01f;
            if (!moved) return _made;

            var rows = Math.Max(RowsPerUnit, 0.001f);
            var plan = PointLight.TextureOf(heights).PlanBitmap(device, rows);
            var angle = Direction * MathF.PI / 180.0f;
            var toSun = -new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var rise = 1.0f / (Math.Max(Length, 0.001f) * rows);
            var reach = (heights.Max - heights.Min) / rise;

            var effect = _effect ??= new PixelShaderEffect(ShaderCode());
            effect.Source1 = plan;
            effect.Source1Mapping = SamplerCoordinateMapping.Offset;
            effect.Source1Interpolation = CanvasImageInterpolation.NearestNeighbor;
            effect.MaxSamplerOffset = (int) Math.Min(MathF.Ceiling(reach + ((heights.Max - heights.Min) * rows) + 8.0f), 4096.0f);
            var p = effect.Properties;
            p["ToSun"] = toSun;
            p["Rise"] = rise;
            p["Tallest"] = heights.Max;
            p["RowsPerUnit"] = rows;
            p["Color"] = new Vector4(Color.R / 255.0f, Color.G / 255.0f, Color.B / 255.0f, 1.0f);

            try
            {
                if (_made is null || !ReferenceEquals(_madeOn, device) || _made.SizeInPixels.Width != heights.Width ||
                    _made.SizeInPixels.Height != heights.Height)
                {
                    _made?.Dispose();
                    _made = new CanvasRenderTarget(device, heights.Width, heights.Height, 96, DirectXPixelFormat.B8G8R8A8UIntNormalized,
                        CanvasAlphaMode.Premultiplied);
                }

                using (var ds = _made.CreateDrawingSession())
                {
                    ds.Clear(Colors.Transparent);
                    ds.DrawImage(effect);
                }
            }
            finally
            {
                effect.Source1 = null;
            }

            _madeOn = device;
            _madeFor = (heights, Direction, Length, RowsPerUnit, Color);
            return _made;
        }
    }

    // a difference of directions folded into -180..180
    private static float Turn(float degrees)
    {
        degrees %= 360.0f;
        return degrees > 180.0f ? degrees - 360.0f : degrees < -180.0f ? degrees + 360.0f : degrees;
    }

    private static byte[] ShaderCode()
    {
        if (_shaderCode is not null) return _shaderCode;

        using var stream = typeof(SunShadow).Assembly.GetManifestResourceStream(ShaderResource)
                           ?? throw new InvalidOperationException($"The sun shadow shader {ShaderResource} isn't in the library.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return _shaderCode = memory.ToArray();
    }

    #endregion
}
