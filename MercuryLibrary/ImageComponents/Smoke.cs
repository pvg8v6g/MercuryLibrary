using System.Numerics;
using Microsoft.Graphics.Canvas;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// A cloud of smoke drawn from code, made of soft noisy puffs. Put it in the canvas' Sprites like any picture: it's
/// drawn over everything before it in the list, and hides what's behind it where it's thick.
///
/// Everything about it comes from Age and Seed, so the same age always looks the same: set Age each update to play it,
/// or to any time to scrub it. Two kinds:
/// - a burst (Looping off): every puff pops out of X, Y over the first moments, rolls outward and slows, grows, hangs
///   thick for Hold of its life, then thins and drifts apart into wisps. Smoke bombs and chest puffs.
/// - a plume (Looping on): puffs keep rising from X, Y, widening, leaning with Drift and fading as they climb, one
///   after another forever. Campfires and chimneys. Give it a SourceWidth and they rise from anywhere along a line that
///   wide instead (centred on X): the spray off the foot of a waterfall, steam off a hot spring, a burning hedge.
/// Each puff is drawn twice, two different puff shapes turning opposite ways, so it churns as it moves. Puffs are lit
/// from above (lighter on top) and tinted with Color.
/// </summary>
public class Smoke : PictureBox
{
    #region Constants

    // the puff shapes, made once per device
    private const int Variants = 4;
    private const int PuffTexels = 64;

    #endregion

    #region Fields

    private static readonly Lock CacheLock = new();
    private static CanvasDevice? _cacheDevice;
    private static CanvasBitmap[]? _puffs;

    #endregion

    #region Properties

    // the colour of the smoke (the shading is added on top of it)
    public Color Color
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 200, 200, 205);

    // how many puffs make it up
    public int Puffs
    {
        get;
        set => SetField(ref field, value);
    } = 24;

    // how wide one puff is when it's grown, in pixels
    public float PuffSize
    {
        get;
        set => SetField(ref field, value);
    } = 48;

    // how far the puffs roll out from X, Y, in pixels (a plume's width at the bottom)
    public float Radius
    {
        get;
        set => SetField(ref field, value);
    } = 60;

    // the puffs start anywhere along a line this wide, centred on X, instead of from one point, in pixels (0 is a point)
    public float SourceWidth
    {
        get;
        set => SetField(ref field, value);
    }

    // how much flatter it spreads up and down than across, 0 to 1 (1 is round; less sits it on the ground)
    public float Squash
    {
        get;
        set => SetField(ref field, value);
    } = 0.6f;

    // how far a puff rises over its life, in pixels
    public float Rise
    {
        get;
        set => SetField(ref field, value);
    } = 30;

    // how far a puff drifts sideways over its life, in pixels (wind; negative is left)
    public float Drift
    {
        get;
        set => SetField(ref field, value);
    }

    // how thick it is, 0 to 1
    public float Density
    {
        get;
        set => SetField(ref field, value);
    } = 0.85f;

    // a puff's life, in seconds (a burst's whole length)
    public float Duration
    {
        get;
        set => SetField(ref field, value);
    } = 2;

    // the share of a puff's life it stays thick before it thins away, 0 to 1
    public float Hold
    {
        get;
        set => SetField(ref field, value);
    } = 0.45f;

    // how much the puffs turn as they go, 0 is still, 1 churns
    public float Churn
    {
        get;
        set => SetField(ref field, value);
    } = 0.5f;

    // off is a burst that plays once; on is a plume that keeps going
    public bool Looping
    {
        get;
        set => SetField(ref field, value);
    }

    // seconds since it started
    public float Age
    {
        get;
        set => SetField(ref field, value);
    }

    // picks where every puff goes
    public int Seed
    {
        get;
        set => SetField(ref field, value);
    }

    #endregion

    #region Drawing

    // draws the smoke onto the scene
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene)
    {
        if (Density <= 0 || Opacity <= 0 || Puffs <= 0 || Duration <= 0 || Age < 0) return;
        if (!Looping && Age >= Duration) return;

        var puffs = Layout();
        if (puffs.Count == 0) return;

        var shapes = PuffShapes(scene.Device);
        using var ds = scene.CreateDrawingSession();

        // back to front, so the nearer puffs cover the ones behind
        puffs.Sort((a, b) => a.Position.Y.CompareTo(b.Position.Y));

        if (CanvasSpriteBatch.IsSupported(scene.Device))
        {
            using var batch = ds.CreateSpriteBatch(CanvasSpriteSortMode.None, CanvasImageInterpolation.Linear, CanvasSpriteOptions.None);
            foreach (var puff in puffs)
            {
                foreach (var (shape, turn, share) in Layers(puff))
                {
                    var alpha = puff.Alpha * share;
                    // a plain colour: the sprite batch multiplies it by its alpha itself, so it mustn't be done here too
                    // (doing it twice darkened every puff as it faded, to black at the end)
                    var tint = new Vector4(Color.R / 255f * puff.Light, Color.G / 255f * puff.Light, Color.B / 255f * puff.Light, alpha);
                    batch.Draw(shapes[shape], Placement(puff, turn), tint);
                }
            }

            return;
        }

        // without sprite batches: untinted, but still shaped and faded
        foreach (var puff in puffs)
        {
            foreach (var (shape, turn, share) in Layers(puff))
            {
                ds.Transform = Placement(puff, turn);
                ds.DrawImage(shapes[shape], 0, 0, shapes[shape].Bounds, puff.Alpha * share);
            }
        }

        ds.Transform = Matrix3x2.Identity;
    }

    // every puff as it is at Age
    private List<Puff> Layout()
    {
        var center = new Vector2(X, Y);
        var count = Math.Min(Puffs, 400);
        var puffs = new List<Puff>(count);

        for (var i = 0; i < count; i++)
        {
            float t;
            Random random;
            if (Looping)
            {
                // each puff is born again every Duration, spaced evenly, with a new path each time
                var lifeAge = Age + (Duration * i / count);
                var cycle = (int) MathF.Floor(lifeAge / Duration);
                t = (lifeAge - (cycle * Duration)) / Duration;
                random = new Random(Mix(Seed, i, cycle));
            }
            else
            {
                random = new Random(Mix(Seed, i, -1));

                // they pop out over the first eighth of the burst, the first ones straight away
                var delay = (float) random.NextDouble() * Duration * 0.12f * ((float) i / count);
                if (Age < delay) continue;
                t = (Age - delay) / Math.Max(Duration - delay, 0.01f);
            }

            if (t is < 0 or >= 1) continue;

            var angle = (float) (random.NextDouble() * Math.PI * 2);
            var distance = Radius * (0.25f + (0.75f * MathF.Sqrt((float) random.NextDouble())));
            var size = PuffSize * (0.7f + (0.6f * (float) random.NextDouble()));
            var spin = ((float) random.NextDouble() - 0.5f) * 2f * Churn * 2.5f;
            var start = (float) (random.NextDouble() * Math.PI * 2);
            var climb = 0.6f + (0.8f * (float) random.NextDouble());
            var hold = Math.Clamp(Hold * (0.8f + (0.4f * (float) random.NextDouble())), 0.05f, 0.95f);
            var light = 0.94f + (0.06f * (float) random.NextDouble());
            var shape = random.Next(Variants);

            Vector2 offset;
            float grown;
            float alpha;
            if (Looping)
            {
                // rising and widening as it climbs
                var spread = distance * (0.3f + (0.7f * t));
                var along = ((float) random.NextDouble() - 0.5f) * SourceWidth;
                offset = new Vector2(along + (MathF.Cos(angle) * spread) + (Drift * t * t), (MathF.Sin(angle) * spread * Squash) - (Rise * climb * t));
                grown = 0.4f + (0.9f * t);
                alpha = Math.Min(1, t / 0.15f) * (t < hold ? 1 : 1 - Smooth((t - hold) / (1 - hold)));
            }
            else
            {
                // rolls out fast and slows, then drifts on a little as it breaks up
                var rolled = 1 - MathF.Pow(1 - Math.Min(1, t / 0.35f), 3);
                var apart = t > hold ? (t - hold) / (1 - hold) : 0;
                var reach = distance * (rolled + (0.3f * apart));
                var along = ((float) random.NextDouble() - 0.5f) * SourceWidth;
                offset = new Vector2(along + (MathF.Cos(angle) * reach) + (Drift * t), (MathF.Sin(angle) * reach * Squash) - (Rise * climb * t));
                grown = 0.45f + (0.55f * rolled) + (0.35f * t);
                alpha = Math.Min(1, t / 0.06f) * (1 - Smooth(apart));
            }

            alpha *= Math.Clamp(Density, 0, 1) * Math.Clamp(Opacity, 0, 1);
            if (alpha <= 0.003f) continue;

            puffs.Add(new Puff(center + offset, size * grown, start + (spin * t), alpha, light, shape));
        }

        return puffs;
    }

    // a puff is drawn as two shapes turning opposite ways, which churns it
    private static IEnumerable<(int Shape, float Turn, float Share)> Layers(Puff puff)
    {
        yield return (puff.Shape, puff.Turn, 0.8f);
        yield return ((puff.Shape + 1) % Variants, -puff.Turn * 0.7f + 1.3f, 0.6f);
    }

    // scales a puff shape to its size, turns it about its middle and moves it into place
    private static Matrix3x2 Placement(Puff puff, float turn)
    {
        var scale = puff.Size / PuffTexels;
        return Matrix3x2.CreateTranslation(-PuffTexels / 2f, -PuffTexels / 2f)
               * Matrix3x2.CreateRotation(turn)
               * Matrix3x2.CreateScale(scale)
               * Matrix3x2.CreateTranslation(puff.Position);
    }

    // the same numbers always give the same seed (HashCode changes every run)
    private static int Mix(int seed, int puff, int cycle)
    {
        unchecked
        {
            var h = (uint) seed * 2654435761u;
            h ^= (uint) puff * 2246822519u;
            h = (h ^ (h >> 15)) * 3266489917u;
            h ^= (uint) cycle * 668265263u;
            h ^= h >> 16;
            return (int) (h & 0x7FFFFFFF);
        }
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - (2 * t));
    }

    private readonly record struct Puff(Vector2 Position, float Size, float Turn, float Alpha, float Light, int Shape);

    #endregion

    #region Puff shapes

    // soft, lumpy white puffs, lighter on top, made from noise once per device
    private static CanvasBitmap[] PuffShapes(CanvasDevice device)
    {
        lock (CacheLock)
        {
            if (_puffs is not null && ReferenceEquals(_cacheDevice, device)) return _puffs;

            if (_puffs is not null)
            {
                foreach (var old in _puffs) old.Dispose();
            }

            _puffs = new CanvasBitmap[Variants];
            for (var v = 0; v < Variants; v++)
            {
                _puffs[v] = CanvasBitmap.CreateFromBytes(device, PuffPixels(v), PuffTexels, PuffTexels, DirectXPixelFormat.B8G8R8A8UIntNormalized);
            }

            _cacheDevice = device;
            return _puffs;
        }
    }

    private static byte[] PuffPixels(int variant)
    {
        var pixels = new byte[PuffTexels * PuffTexels * 4];
        var seed = 1009 + (variant * 7919);

        for (var row = 0; row < PuffTexels; row++)
        {
            for (var column = 0; column < PuffTexels; column++)
            {
                var x = (((column + 0.5f) / PuffTexels) * 2) - 1;
                var y = (((row + 0.5f) / PuffTexels) * 2) - 1;
                var r = MathF.Sqrt((x * x) + (y * y));

                // a lumpy edge: the radius pushed in and out by noise, then a soft falloff
                var lumps = Fbm((x * 2.2f) + 10, (y * 2.2f) + 10, seed);
                var edge = r + ((lumps - 0.5f) * 0.55f);
                var shape = 1 - Smooth((edge - 0.35f) / 0.6f);
                if (shape <= 0) continue;

                // denser in places, and lit from above: the top is the smoke's own colour, the bottom a little darker
                var inside = Fbm((x * 4.5f) + 3, (y * 4.5f) + 7, seed + 17);
                var a = shape * (0.85f + (0.15f * inside));
                var light = Math.Clamp(1.0f - (0.14f * ((y + 1) / 2)) + ((inside - 0.5f) * 0.08f), 0, 1);

                var i = ((row * PuffTexels) + column) * 4;
                var value = (byte) Math.Clamp(light * a * 255, 0, 255);
                pixels[i] = value;
                pixels[i + 1] = value;
                pixels[i + 2] = value;
                pixels[i + 3] = (byte) Math.Clamp(a * 255, 0, 255);
            }
        }

        return pixels;
    }

    // four octaves of smooth value noise, 0 to 1
    private static float Fbm(float x, float y, int seed)
    {
        float sum = 0, amplitude = 0.5f, total = 0;
        for (var octave = 0; octave < 4; octave++)
        {
            sum += Noise(x, y, seed + (octave * 101)) * amplitude;
            total += amplitude;
            x *= 2;
            y *= 2;
            amplitude *= 0.5f;
        }

        return sum / total;
    }

    private static float Noise(float x, float y, int seed)
    {
        var x0 = (int) MathF.Floor(x);
        var y0 = (int) MathF.Floor(y);
        var fx = Smooth(x - x0);
        var fy = Smooth(y - y0);

        var top = Lerp(Hash(x0, y0, seed), Hash(x0 + 1, y0, seed), fx);
        var bottom = Lerp(Hash(x0, y0 + 1, seed), Hash(x0 + 1, y0 + 1, seed), fx);
        return Lerp(top, bottom, fy);
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint) ((x * 374761393) + (y * 668265263) + (seed * 982451653));
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (float) 0xFFFFFF;
        }
    }

    #endregion
}
