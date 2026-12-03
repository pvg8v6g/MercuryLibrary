using System.Numerics;
using Windows.Foundation;
using MercuryLibrary.Enumerations;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Takes the screen away, the way a battle starts: put it last in the canvas' Sprites and it redraws everything drawn
/// before it as the transition, from X, Y (the point it starts from, in screen pixels). Progress runs it from 0 (the
/// screen as it is) to 1 (fully black), so whoever owns it moves Progress along once an update.
///
/// TintColor and TintStrength colour the screen before it breaks up (red for an ambush): the picture's brightness in the
/// tint colour, mixed in by the strength. The same Seed always breaks the screen the same way.
/// </summary>
public class ScreenTransition : PictureBox
{
    #region Properties

    public TransitionStyle Style
    {
        get;
        set => SetField(ref field, value);
    }

    // 0 is the screen as it is, 1 is black
    public float Progress
    {
        get;
        set => SetField(ref field, value);
    }

    public int Seed
    {
        get;
        set => SetField(ref field, value);
    }

    #endregion

    #region Methods

    // the scene is copied and tinted, then drawn back over itself as the transition
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene)
    {
        var progress = Math.Clamp(Progress, 0.0f, 1.0f);
        if (progress <= 0.0f && TintStrength <= 0.0f) return;

        var size = scene.Size;
        using var copy = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, scene.Dpi);
        using (var copyDs = copy.CreateDrawingSession())
        {
            copyDs.Clear(Colors.Transparent);
            copyDs.DrawImage(scene);
        }

        using var tinted = Tinted(copy);
        using var source = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, scene.Dpi);
        using (var sourceDs = source.CreateDrawingSession())
        {
            sourceDs.Clear(Colors.Black);
            sourceDs.DrawImage(tinted);
        }

        var origin = new Vector2(Math.Clamp(X, 0, (float) size.Width), Math.Clamp(Y, 0, (float) size.Height));
        using var ds = scene.CreateDrawingSession();
        ds.Clear(Colors.Black);
        var shape = new Shape(sender, ds, source, origin, (float) size.Width, (float) size.Height, progress, Seed);
        switch (Style)
        {
            case TransitionStyle.Shatter:
                Shatter(shape);
                break;
            case TransitionStyle.SunFlare:
                SunFlare(shape);
                break;
            case TransitionStyle.Swirl:
                Swirl(shape);
                break;
            case TransitionStyle.Mosaic:
                Mosaic(shape);
                break;
            case TransitionStyle.ZoomBlur:
                ZoomBlur(shape);
                break;
            case TransitionStyle.Slash:
                Slash(shape);
                break;
            case TransitionStyle.InkBleed:
                InkBleed(shape);
                break;
            default:
                ds.DrawImage(source, new Rect(0, 0, size.Width, size.Height), new Rect(0, 0, size.Width, size.Height), 1.0f - progress);
                break;
        }
    }

    #endregion

    #region Private Methods

    // the picture's brightness in the tint colour, mixed in by the strength
    private ColorMatrixEffect Tinted(ICanvasImage image)
    {
        var t = Math.Clamp(TintStrength, 0.0f, 1.0f);
        const float boost = 1.6f;
        var r = TintColor.R / 255.0f * boost * t;
        var g = TintColor.G / 255.0f * boost * t;
        var b = TintColor.B / 255.0f * boost * t;
        var keep = 1.0f - t;
        return new ColorMatrixEffect
        {
            Source = image,
            ColorMatrix = new Matrix5x4
            {
                M11 = keep + (0.30f * r), M12 = 0.30f * g, M13 = 0.30f * b,
                M21 = 0.59f * r, M22 = keep + (0.59f * g), M23 = 0.59f * b,
                M31 = 0.11f * r, M32 = 0.11f * g, M33 = keep + (0.11f * b),
                M44 = 1.0f
            }
        };
    }

    // cracks run out from the point, then the screen breaks into shards that fly out and fall away
    private static void Shatter(Shape s)
    {
        const int rays = 11;
        const int rings = 4;
        var random = new Random(s.Seed);

        // the rays out from the point, unevenly spaced, and where each crosses each ring (the last ring is far off screen)
        var angles = new float[rays];
        for (var i = 0; i < rays; i++) angles[i] = (MathF.Tau * i / rays) + ((random.NextSingle() - 0.5f) * 0.7f * MathF.Tau / rays);
        var points = new Vector2[rays, rings + 1];
        for (var k = 1; k <= rings; k++)
        {
            for (var i = 0; i < rays; i++)
            {
                var radius = k == rings ? s.Reach * 1.6f : s.Reach * MathF.Pow((float) k / rings, 1.4f) * (0.8f + (random.NextSingle() * 0.4f));
                points[i, k] = s.Origin + (radius * new Vector2(MathF.Cos(angles[i]), MathF.Sin(angles[i])));
            }
        }

        var shards = new List<Vector2[]>();
        for (var i = 0; i < rays; i++)
        {
            var next = (i + 1) % rays;
            shards.Add([s.Origin, points[i, 1], points[next, 1]]);
            for (var k = 1; k < rings; k++) shards.Add([points[i, k], points[next, k], points[next, k + 1], points[i, k + 1]]);
        }

        var crack = Ease(Span(s.Progress, 0.0f, 0.3f));
        var breaking = Span(s.Progress, 0.3f, 1.0f);
        if (breaking <= 0.0f)
        {
            s.Ds.DrawImage(s.Source);

            // the cracks reach out from the point, a flash where it was struck
            var length = crack * s.Reach;
            for (var i = 0; i < rays; i++)
            {
                var from = s.Origin;
                for (var k = 1; k <= rings; k++)
                {
                    var to = points[i, k];
                    var left = length - Vector2.Distance(s.Origin, from);
                    if (left <= 0) break;

                    var segment = to - from;
                    var end = segment.Length() <= left ? to : from + (Vector2.Normalize(segment) * left);
                    CrackLine(s.Ds, from, end, 1.0f);
                    from = to;
                }

                // the rings crack once the rays have passed them
                for (var k = 1; k < rings; k++)
                {
                    if (Vector2.Distance(s.Origin, points[i, k]) > length || Vector2.Distance(s.Origin, points[(i + 1) % rays, k]) > length) continue;
                    CrackLine(s.Ds, points[i, k], points[(i + 1) % rays, k], 0.8f);
                }
            }

            Glow(s, s.Origin, 30 + (90 * crack), Color.FromArgb(255, 255, 255, 255), (1.0f - crack) * 0.9f);
            return;
        }

        // each shard goes when its turn comes, those near the point first
        foreach (var shard in shards)
        {
            var centre = shard.Aggregate(Vector2.Zero, (sum, x) => sum + x) / shard.Length;
            var away = centre - s.Origin;
            var direction = away.LengthSquared() < 1 ? new Vector2(0, -1) : Vector2.Normalize(away);
            var delay = (random.NextSingle() * 0.12f) + (Math.Min(1.0f, away.Length() / s.Reach) * 0.23f);
            var spin = (random.NextSingle() - 0.5f) * 2.4f;
            var local = Span(breaking, delay, delay + 0.65f);

            var drop = local * local;
            var offset = (direction * drop * 0.45f * s.Reach) + new Vector2(0, drop * s.Height * 0.9f);
            var scale = 1.0f - (0.35f * local);
            s.Ds.Transform = Matrix3x2.CreateTranslation(-centre) * Matrix3x2.CreateRotation(spin * local) *
                             Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(centre + offset);

            using var geometry = CanvasGeometry.CreatePolygon(s.Sender, shard);
            var opacity = 1.0f - MathF.Pow(local, 1.5f);
            using (s.Ds.CreateLayer(opacity, geometry))
            {
                s.Ds.DrawImage(s.Source);
            }

            s.Ds.DrawGeometry(geometry, Color.FromArgb((byte) (200 * opacity), 255, 255, 255), 1.5f);
            s.Ds.Transform = Matrix3x2.Identity;
        }
    }

    // a glass crack: a soft glow under a thin bright line
    private static void CrackLine(CanvasDrawingSession ds, Vector2 from, Vector2 to, float strength)
    {
        ds.DrawLine(from, to, Color.FromArgb((byte) (90 * strength), 200, 230, 255), 6);
        ds.DrawLine(from, to, Color.FromArgb((byte) (255 * strength), 255, 255, 255), 2);
    }

    // a bright yellow flare blooms at the point, then the screen zooms into it and burns out
    private static void SunFlare(Shape s)
    {
        var bloom = Ease(Span(s.Progress, 0.0f, 0.5f));
        var zoom = Span(s.Progress, 0.3f, 0.9f);
        var burn = Span(s.Progress, 0.88f, 1.0f);

        var scale = 1.0f + (5.0f * zoom * zoom);
        s.Ds.Transform = Matrix3x2.CreateScale(scale, s.Origin);
        s.Ds.DrawImage(s.Source);
        s.Ds.Transform = Matrix3x2.Identity;

        var screen = new Rect(0, 0, s.Width, s.Height);
        s.Ds.FillRectangle(screen, Color.FromArgb((byte) (255 * Math.Min(1.0f, (0.12f * bloom) + (0.95f * zoom * zoom))), 255, 226, 140));

        s.Ds.Blend = CanvasBlend.Add;

        // the core and its wide halo
        Glow(s, s.Origin, 60 + (380 * bloom) + (1400 * zoom), Color.FromArgb(255, 255, 240, 170), bloom);
        Glow(s, s.Origin, 25 + (90 * bloom), Color.FromArgb(255, 255, 255, 255), bloom);

        // the long sideways streak
        using (var streak = Gradient(s, Color.FromArgb(255, 255, 214, 110)))
        {
            streak.Center = s.Origin;
            streak.RadiusX = s.Width * 0.75f * bloom;
            streak.RadiusY = 3 + (7 * bloom);
            s.Ds.FillEllipse(s.Origin, streak.RadiusX, streak.RadiusY, streak);
        }

        // rays turning slowly round the point
        for (var i = 0; i < 8; i++)
        {
            var angle = (MathF.Tau * i / 8) + (s.Progress * 0.6f);
            var length = (120 + (i % 2 * 80)) * bloom;
            var end = s.Origin + (length * new Vector2(MathF.Cos(angle), MathF.Sin(angle)));
            s.Ds.DrawLine(s.Origin, end, Color.FromArgb((byte) (110 * bloom), 255, 236, 160), 2);
        }

        // ghosts of the lens along the line through the middle of the screen
        var centre = new Vector2(s.Width / 2, s.Height / 2);
        float[] places = [0.45f, 1.25f, 1.6f, 2.1f];
        float[] sizes = [26, 54, 18, 70];
        Color[] colours = [Color.FromArgb(255, 255, 200, 90), Color.FromArgb(255, 255, 160, 60), Color.FromArgb(255, 200, 255, 160), Color.FromArgb(255, 255, 220, 120)];
        for (var i = 0; i < places.Length; i++)
        {
            var at = s.Origin + ((centre - s.Origin) * places[i]);
            Glow(s, at, sizes[i] * (0.5f + bloom), colours[i], 0.35f * bloom * (1.0f - zoom));
        }

        s.Ds.Blend = CanvasBlend.SourceOver;
        s.Ds.FillRectangle(screen, Color.FromArgb((byte) (255 * burn), 0, 0, 0));
    }

    // nested discs around the point, each turned further the closer it is, while the whole picture is drawn in
    private static void Swirl(Shape s)
    {
        const int discs = 32;
        var twist = Ease(s.Progress);
        var pull = 1.0f - (0.55f * twist * twist);
        var turn = MathF.Tau * 1.6f * twist;

        for (var k = 0; k < discs; k++)
        {
            var share = 1.0f - ((float) k / discs);
            var radius = s.Reach * 1.05f * share;
            var angle = turn * (1.0f - share) * (1.0f - share * 0.3f);
            s.Ds.Transform = Matrix3x2.CreateRotation(angle, s.Origin) * Matrix3x2.CreateScale(pull, s.Origin);
            using var disc = CanvasGeometry.CreateCircle(s.Sender, s.Origin, radius);
            using (s.Ds.CreateLayer(1.0f, disc))
            {
                s.Ds.DrawImage(s.Source);
            }
        }

        s.Ds.Transform = Matrix3x2.Identity;
        Darken(s, Span(s.Progress, 0.45f, 1.0f));
    }

    // big square pixels spread out from the point and grow, then the screen goes dark
    private static void Mosaic(Shape s)
    {
        var grow = Ease(Span(s.Progress, 0.0f, 0.8f));
        var block = 1.0f + (47.0f * grow);
        var reach = s.Reach * 1.1f * Ease(Span(s.Progress, 0.0f, 0.55f));

        s.Ds.DrawImage(s.Source);
        if (reach > 0 && block > 1.5f)
        {
            var smallWidth = Math.Max(1.0f, MathF.Ceiling(s.Width / block));
            var smallHeight = Math.Max(1.0f, MathF.Ceiling(s.Height / block));
            using var small = new CanvasRenderTarget(s.Sender, smallWidth, smallHeight, 96);
            using (var smallDs = small.CreateDrawingSession())
            {
                smallDs.DrawImage(s.Source, new Rect(0, 0, smallWidth, smallHeight), new Rect(0, 0, s.Width, s.Height), 1.0f, CanvasImageInterpolation.Linear);
            }

            using var circle = CanvasGeometry.CreateCircle(s.Sender, s.Origin, reach);
            using (s.Ds.CreateLayer(1.0f, circle))
            {
                s.Ds.DrawImage(small, new Rect(0, 0, smallWidth * block, smallHeight * block), new Rect(0, 0, smallWidth, smallHeight), 1.0f, CanvasImageInterpolation.NearestNeighbor);
            }
        }

        Darken(s, Span(s.Progress, 0.6f, 1.0f));
    }

    // copies of the screen, each bigger than the last, averaged into a rush toward the point
    private static void ZoomBlur(Shape s)
    {
        const int copies = 14;
        var rush = Ease(s.Progress);
        var spread = 1.4f * rush;
        var zoom = 1.0f + (0.8f * rush * rush);
        for (var i = 0; i < copies; i++)
        {
            var scale = zoom * (1.0f + (spread * i / (copies - 1)));
            s.Ds.Transform = Matrix3x2.CreateScale(scale, s.Origin);
            s.Ds.DrawImage(s.Source, new Rect(0, 0, s.Width, s.Height), new Rect(0, 0, s.Width, s.Height), 1.0f / (i + 1));
        }

        s.Ds.Transform = Matrix3x2.Identity;
        Darken(s, Span(s.Progress, 0.5f, 1.0f));
    }

    // a bright cut flashes across through the point, then the two halves slide apart
    private static void Slash(Shape s)
    {
        var random = new Random(s.Seed);
        var angle = (-25.0f + ((random.NextSingle() - 0.5f) * 20.0f)) * MathF.PI / 180.0f;
        var along = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        var across = new Vector2(-along.Y, along.X);
        var far = s.Reach * 3.0f;

        var cut = Ease(Span(s.Progress, 0.0f, 0.22f));
        var apart = Span(s.Progress, 0.25f, 1.0f);
        var slide = apart * apart * 0.55f * s.Reach;
        var fade = 1.0f - Span(s.Progress, 0.55f, 1.0f);

        var a = s.Origin - (along * far);
        var b = s.Origin + (along * far);
        Vector2[][] halves = [[a, b, b + (across * far), a + (across * far)], [a, b, b - (across * far), a - (across * far)]];
        for (var h = 0; h < halves.Length; h++)
        {
            var side = h == 0 ? 1.0f : -1.0f;
            s.Ds.Transform = Matrix3x2.CreateTranslation((across * side * slide) + (along * side * slide * 0.35f));
            using var half = CanvasGeometry.CreatePolygon(s.Sender, halves[h]);
            using (s.Ds.CreateLayer(fade, half))
            {
                s.Ds.DrawImage(s.Source);
            }
        }

        s.Ds.Transform = Matrix3x2.Identity;

        // the cut itself, drawn across and glowing, gone soon after the halves start to part
        var glow = 1.0f - Span(s.Progress, 0.25f, 0.45f);
        if (glow <= 0) return;

        var start = s.Origin - (along * s.Reach * 1.2f);
        var end = start + (along * s.Reach * 2.4f * cut);
        s.Ds.DrawLine(start, end, Color.FromArgb((byte) (80 * glow), 255, 255, 255), 18);
        s.Ds.DrawLine(start, end, Color.FromArgb((byte) (160 * glow), 230, 240, 255), 7);
        s.Ds.DrawLine(start, end, Color.FromArgb((byte) (255 * glow), 255, 255, 255), 2.5f);
    }

    // black ink spreads from the point with a wobbling edge, and drops splash ahead of it
    private static void InkBleed(Shape s)
    {
        const int points = 120;
        var random = new Random(s.Seed);
        var phases = Enumerable.Range(0, 4).Select(_ => random.NextSingle() * MathF.Tau).ToArray();
        var spread = Ease(s.Progress);
        var radius = s.Reach * 1.9f * spread;
        var wobble = s.Progress * 2.0f;

        s.Ds.DrawImage(s.Source);
        if (radius <= 0) return;

        var edge = new Vector2[points];
        for (var i = 0; i < points; i++)
        {
            var angle = MathF.Tau * i / points;
            var shape = 1.0f +
                        (0.18f * MathF.Sin((3 * angle) + phases[0] + wobble)) +
                        (0.12f * MathF.Sin((7 * angle) + phases[1] - wobble)) +
                        (0.08f * MathF.Sin((13 * angle) + phases[2] + (wobble * 1.5f))) +
                        (0.06f * MathF.Sin((23 * angle) + phases[3]));
            edge[i] = s.Origin + (radius * shape * new Vector2(MathF.Cos(angle), MathF.Sin(angle)));
        }

        var ink = Color.FromArgb(255, 6, 4, 10);

        // a soft rim just outside the ink, then the ink
        using (var rim = CanvasGeometry.CreatePolygon(s.Sender, edge.Select(x => s.Origin + ((x - s.Origin) * 1.04f)).ToArray()))
        {
            s.Ds.FillGeometry(rim, Color.FromArgb(120, 6, 4, 10));
        }

        using (var blob = CanvasGeometry.CreatePolygon(s.Sender, edge))
        {
            s.Ds.FillGeometry(blob, ink);
        }

        // drops thrown out ahead of the edge
        for (var i = 0; i < 9; i++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var distance = radius * (1.05f + (random.NextSingle() * 0.45f));
            var size = radius * (0.04f + (random.NextSingle() * 0.12f));
            s.Ds.FillCircle(s.Origin + (distance * new Vector2(MathF.Cos(angle), MathF.Sin(angle))), size, ink);
        }
    }

    // a soft round light, brightest in the middle
    private static void Glow(Shape s, Vector2 at, float radius, Color colour, float strength)
    {
        if (radius <= 0 || strength <= 0) return;

        var faded = Color.FromArgb((byte) (255 * Math.Clamp(strength, 0.0f, 1.0f)), colour.R, colour.G, colour.B);
        using var brush = Gradient(s, faded);
        brush.Center = at;
        brush.RadiusX = radius;
        brush.RadiusY = radius;
        s.Ds.FillCircle(at, radius, brush);
    }

    private static CanvasRadialGradientBrush Gradient(Shape s, Color colour)
    {
        CanvasGradientStop[] stops =
        [
            new() { Position = 0.0f, Color = colour },
            new() { Position = 0.3f, Color = Color.FromArgb((byte) (colour.A * 0.55f), colour.R, colour.G, colour.B) },
            new() { Position = 1.0f, Color = Color.FromArgb(0, colour.R, colour.G, colour.B) }
        ];
        return new CanvasRadialGradientBrush(s.Sender, stops);
    }

    private static void Darken(Shape s, float amount)
    {
        if (amount <= 0) return;

        s.Ds.FillRectangle(new Rect(0, 0, s.Width, s.Height), Color.FromArgb((byte) (255 * Math.Min(1.0f, amount)), 0, 0, 0));
    }

    // how far through from a to b the value is, 0 to 1
    private static float Span(float value, float a, float b) => Math.Clamp((value - a) / (b - a), 0.0f, 1.0f);

    private static float Ease(float t) => t * t * (3 - (2 * t));

    #endregion

    #region Types

    // what every transition draws with: the drawing session on the scene, the tinted picture of the screen, the point
    // and the furthest corner from it
    private readonly record struct Shape(ICanvasResourceCreatorWithDpi Sender, CanvasDrawingSession Ds, CanvasRenderTarget Source, Vector2 Origin, float Width, float Height, float Progress, int Seed)
    {
        public float Reach => MathF.Max(MathF.Max(Vector2.Distance(Vector2.Zero, Origin), Vector2.Distance(new Vector2(Width, 0), Origin)),
                                        MathF.Max(Vector2.Distance(new Vector2(0, Height), Origin), Vector2.Distance(new Vector2(Width, Height), Origin)));
    }

    #endregion
}
