using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// A bolt of lightning drawn from code, from X, Y to X + ToX, Y + ToY. Put it in the canvas' Sprites like any picture:
/// its light is added onto everything drawn before it in the list.
///
/// The shape is a straight line split in half again and again, each new midpoint pushed sideways by a random amount that
/// halves at every split, so it's jagged at every scale, with thinner forks that die out. The same Seed always gives the
/// same bolt, so change it to make the bolt crackle. It's drawn three times and added together: a wide soft halo in its
/// colour, a tighter glow, and a thin white-hot core, plus a glow on the ground where it lands and a faint flash over
/// the whole scene. Intensity fades all of it (0 draws nothing).
/// </summary>
public class Lightning : PictureBox
{
    #region Constants

    // how many times the line is split: 2^6 = 64 segments, plenty at any size
    private const int Detail = 6;

    #endregion

    #region Properties

    // where it ends, from X and Y, in pixels
    public float ToX
    {
        get;
        set => SetField(ref field, value);
    }

    public float ToY
    {
        get;
        set => SetField(ref field, value);
    }

    // the colour of the halo, glow and ground flash; the core is always white-hot
    public Color Color
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 110, 160, 255);

    // how wide the white-hot core is, in pixels
    public float Thickness
    {
        get;
        set => SetField(ref field, value);
    } = 2;

    // how far the coloured glow spreads from the core, in pixels
    public float Glow
    {
        get;
        set => SetField(ref field, value);
    } = 8;

    // how far the first split pushes sideways, as a share of the bolt's length (0 is a straight line)
    public float Jaggedness
    {
        get;
        set => SetField(ref field, value);
    } = 0.22f;

    // the chance of a fork at each place one can split off, 0 to 1
    public float Branches
    {
        get;
        set => SetField(ref field, value);
    } = 0.35f;

    // the radius of the glow where it lands, in pixels (0 is none)
    public float GroundFlash
    {
        get;
        set => SetField(ref field, value);
    } = 50;

    // how much the whole scene lights up, 0 to 1 (the caller sets it on the first frames of a strike)
    public float SceneFlash
    {
        get;
        set => SetField(ref field, value);
    }

    // 0 to 1 (a little over 1 is a bright flash)
    public float Intensity
    {
        get;
        set => SetField(ref field, value);
    } = 1;

    // picks the bolt's shape
    public int Seed
    {
        get;
        set => SetField(ref field, value);
    }

    #endregion

    #region Drawing

    // adds the bolt's light onto the scene
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene)
    {
        if (Intensity <= 0) return;

        var start = new Vector2(X, Y);
        var end = new Vector2(X + ToX, Y + ToY);
        var segments = new List<(Vector2 A, Vector2 B, float Strength)>();
        Bolt(start, end, new Random(Seed), Detail, Jaggedness, Branches, 0, segments);

        var brightness = Math.Min(Intensity, 1.5f);
        using var round = new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round, LineJoin = CanvasLineJoin.Round };

        using var ds = scene.CreateDrawingSession();
        ds.Blend = CanvasBlend.Add;

        // the whole scene lights up a little, then the ground where it lands
        if (SceneFlash > 0) ds.FillRectangle(0, 0, (float) scene.Size.Width, (float) scene.Size.Height, Faded(Color, SceneFlash * 0.25f));
        if (GroundFlash > 0)
        {
            using var brush = new CanvasRadialGradientBrush(sender, Faded(Color, 0.45f * Math.Min(brightness, 1)), Colors.Transparent)
            {
                Center = end,
                RadiusX = GroundFlash,
                RadiusY = GroundFlash
            };
            ds.FillCircle(end, GroundFlash, brush);
        }

        // halo and glow: the lines drawn wide and blurred, in the bolt's colour
        foreach (var (width, blur, gain) in new[] { (Glow * 2.0f, Glow, 0.55f), (Glow * 0.8f, Glow * 0.35f, 0.9f) })
        {
            using var lines = new CanvasCommandList(sender);
            using (var lds = lines.CreateDrawingSession())
            {
                foreach (var (a, b, strength) in segments)
                {
                    lds.DrawLine(a, b, Faded(Color, strength * gain * Math.Min(brightness, 1)), Math.Max(1, width * (0.5f + 0.5f * strength)), round);
                }
            }

            using var blurred = new GaussianBlurEffect { Source = lines, BlurAmount = Math.Max(0.1f, blur), BorderMode = EffectBorderMode.Soft };
            ds.DrawImage(blurred);
        }

        // the white-hot core
        foreach (var (a, b, strength) in segments)
        {
            ds.DrawLine(a, b, Faded(Colors.White, strength * Math.Min(brightness, 1)), Math.Max(1, Thickness * (0.5f + 0.5f * strength)), round);
        }
    }

    // the bolt's segments: the line split Detail times, each midpoint pushed sideways, and forks off some of them
    private static void Bolt(Vector2 start, Vector2 end, Random random, int detail, float jag, float branches, int depth, List<(Vector2, Vector2, float)> segments)
    {
        var points = new List<Vector2> { start, end };
        var length = Vector2.Distance(start, end);
        var push = length * jag;
        for (var split = 0; split < detail; split++)
        {
            var next = new List<Vector2>(points.Count * 2) { points[0] };
            for (var i = 0; i < points.Count - 1; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                var along = b - a;
                var side = along.LengthSquared() > 0 ? Vector2.Normalize(new Vector2(-along.Y, along.X)) : Vector2.Zero;
                next.Add(((a + b) / 2) + (side * (float) ((random.NextDouble() * 2) - 1) * push));
                next.Add(b);
            }

            points = next;
            push *= 0.5f;
        }

        var strength = depth == 0 ? 1.0f : 0.55f;
        for (var i = 0; i < points.Count - 1; i++) segments.Add((points[i], points[i + 1], strength));
        if (depth >= 2) return;

        // forks: thinner, dimmer, shorter the further along they split off
        for (var i = 2; i < points.Count - 4; i += 4)
        {
            if (random.NextDouble() > branches) continue;

            var from = points[i];
            var ahead = points[Math.Min(points.Count - 1, i + 6)] - from;
            var angle = MathF.Atan2(ahead.Y, ahead.X) + ((random.Next(2) == 0 ? -1 : 1) * (float) (Math.PI / 180 * (20 + (random.NextDouble() * 25))));
            var reach = length * (float) (0.15 + (random.NextDouble() * 0.2)) * (1 - ((float) i / points.Count));
            var tip = from + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach);
            Bolt(from, tip, random, 4, 0.3f, branches * 0.6f, depth + 1, segments);
        }
    }

    // a colour at a share of full strength (added light, so the alpha is how much of it adds)
    private static Color Faded(Color color, float amount)
    {
        return Color.FromArgb((byte) Math.Clamp(amount * 255, 0, 255), color.R, color.G, color.B);
    }

    #endregion
}
