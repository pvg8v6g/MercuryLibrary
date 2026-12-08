using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Fog or mist drawn from code, drifting over an area of the canvas (the whole canvas when Width and Height are 0). Put
/// it in the canvas' Sprites like any picture: it's drawn over everything before it in the list. Put it before a
/// LightMap and the night darkens it and lamps light it, the way real fog catches lamplight.
///
/// It's made from one soft noise picture that tiles, made once per device, so nothing needs to be loaded. Two copies
/// of it drift with the wind at different sizes and speeds and are mixed, so the fog keeps changing shape instead of
/// sliding by as one sheet. A third, far bigger copy thins it out in places (Patchiness), for banks of mist with clear
/// air between. It moves on its own with the canvas clock; set ScrollX and ScrollY to the camera's position so it
/// stays put in the world when the view moves. An area's edges fade out over Feather pixels.
/// </summary>
public class Fog : PictureBox
{
    #region Constants

    // the noise picture: 256 pixels, tiling, its coarsest bumps 4 to a side
    private const int Texels = 256;
    private const int Period = 4;

    #endregion

    #region Fields

    private static readonly Lock CacheLock = new();
    private static CanvasDevice? _cacheDevice;
    private static CanvasBitmap? _noise;

    #endregion

    #region Properties

    // the size of the area it covers, in pixels from X, Y (0 is the whole canvas)
    public float Width
    {
        get;
        set => SetField(ref field, value);
    }

    public float Height
    {
        get;
        set => SetField(ref field, value);
    }

    public Color Color
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 220, 225, 232);

    // how thick it is, 0 to 1 (1 hides the scene where the fog is thickest)
    public float Density
    {
        get;
        set => SetField(ref field, value);
    } = 0.5f;

    // how big the wisps are, in pixels across one of the noise picture's tiles
    public float Scale
    {
        get;
        set => SetField(ref field, value);
    } = 480;

    // drift in pixels a second (negative is left or up)
    public float WindX
    {
        get;
        set => SetField(ref field, value);
    } = 12;

    public float WindY
    {
        get;
        set => SetField(ref field, value);
    } = 3;

    // how much it breaks into banks with clear air between them, 0 (an even blanket) to 1
    public float Patchiness
    {
        get;
        set => SetField(ref field, value);
    } = 0.5f;

    // how far an area's edges fade out, in pixels (unused when it covers the whole canvas)
    public float Feather
    {
        get;
        set => SetField(ref field, value);
    } = 48;

    // 0 to 1, fades all of it (for fading fog in and out)
    public float Intensity
    {
        get;
        set => SetField(ref field, value);
    } = 1;

    // the camera's position, so the fog stays put in the world
    public float ScrollX
    {
        get;
        set => SetField(ref field, value);
    }

    public float ScrollY
    {
        get;
        set => SetField(ref field, value);
    }

    #endregion

    #region Drawing

    // draws the fog over the scene
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, double seconds)
    {
        var thickness = Math.Clamp(Density, 0, 1) * Math.Clamp(Intensity, 0, 1);
        if (thickness <= 0 || Scale <= 0) return;

        var whole = Width <= 0 || Height <= 0;
        var area = whole ? new Rect(0, 0, scene.Size.Width, scene.Size.Height) : new Rect(X, Y, Width, Height);
        var noise = NoisePicture(scene.Device);
        var disposables = new List<IDisposable>();

        try
        {
            // the noise repeating forever in every direction
            var tiled = new BorderEffect { Source = noise, ExtendX = CanvasEdgeBehavior.Wrap, ExtendY = CanvasEdgeBehavior.Wrap };
            disposables.Add(tiled);

            var time = (float) seconds;
            var fine = Layer(tiled, Scale, 1.0f, time, 0, disposables);
            var coarse = Layer(tiled, Scale * 1.9f, 0.6f, time, 0.37f, disposables);
            var banks = Layer(tiled, Scale * 4.5f, 0.35f, time, 0.71f, disposables);

            // the two drifting layers mixed, so it changes shape as it moves
            var mixed = new ArithmeticCompositeEffect { Source1 = fine, Source2 = coarse, Source1Amount = 0.5f, Source2Amount = 0.5f, MultiplyAmount = 0.6f, ClampOutput = true };
            disposables.Add(mixed);

            // thinned where the big layer is thin: patch * mixed * banks + (1 - patch) * mixed
            var patch = Math.Clamp(Patchiness, 0, 1);
            var patched = new ArithmeticCompositeEffect { Source1 = mixed, Source2 = banks, MultiplyAmount = patch * 1.6f, Source1Amount = 1 - patch, ClampOutput = true };
            disposables.Add(patched);

            // white noise turned into the fog's colour, as thick as asked
            var coloured = new ColorMatrixEffect
            {
                Source = patched,
                ColorMatrix = new Matrix5x4
                {
                    M44 = thickness,
                    M51 = Color.R / 255f,
                    M52 = Color.G / 255f,
                    M53 = Color.B / 255f
                },
                ClampOutput = true
            };
            disposables.Add(coloured);

            ICanvasImage fog = new CropEffect { Source = coloured, SourceRectangle = area };
            disposables.Add((IDisposable) fog);

            // an area fades out at its edges
            if (!whole && Feather > 0)
            {
                var edge = Math.Min(Feather, (float) Math.Min(area.Width, area.Height) / 2);
                var shape = new CanvasCommandList(sender);
                disposables.Add(shape);
                using (var ds = shape.CreateDrawingSession())
                {
                    var inner = new Rect(area.X + edge, area.Y + edge, Math.Max(1, area.Width - (edge * 2)), Math.Max(1, area.Height - (edge * 2)));
                    ds.FillRoundedRectangle(inner, edge, edge, Microsoft.UI.Colors.White);
                }

                var soft = new GaussianBlurEffect { Source = shape, BlurAmount = edge / 2, BorderMode = EffectBorderMode.Soft };
                var masked = new AlphaMaskEffect { Source = fog, AlphaMask = soft };
                disposables.Add(soft);
                disposables.Add(masked);
                fog = masked;
            }

            using var session = scene.CreateDrawingSession();
            session.DrawImage(fog);
        }
        finally
        {
            for (var i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
        }
    }

    // one copy of the noise: scaled so a tile is `size` pixels, drifting with the wind at `speed`, fixed to the world
    private Transform2DEffect Layer(ICanvasImage tiled, float size, float speed, float time, float shift, List<IDisposable> disposables)
    {
        var scale = size / Texels;
        var x = (WindX * speed * time) - ScrollX + (shift * size);
        var y = (WindY * speed * time) - ScrollY + (shift * size * 0.6f);

        // kept within one tile, so the numbers stay small however long it runs
        x %= size;
        y %= size;

        var layer = new Transform2DEffect
        {
            Source = tiled,
            TransformMatrix = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(x, y),
            InterpolationMode = CanvasImageInterpolation.Linear
        };
        disposables.Add(layer);
        return layer;
    }

    #endregion

    #region Noise picture

    // soft white wisps whose see-through amount is the noise, tiling on every side, made once per device
    private static CanvasBitmap NoisePicture(CanvasDevice device)
    {
        lock (CacheLock)
        {
            if (_noise is not null && ReferenceEquals(_cacheDevice, device)) return _noise;

            _noise?.Dispose();
            var pixels = new byte[Texels * Texels * 4];
            for (var row = 0; row < Texels; row++)
            {
                for (var column = 0; column < Texels; column++)
                {
                    var n = Fbm((float) column / Texels * Period, (float) row / Texels * Period);

                    // a little more contrast, so it's wisps and gaps rather than an even grey
                    var a = Smooth((n - 0.28f) / 0.5f);
                    var value = (byte) Math.Clamp(a * 255, 0, 255);
                    var i = ((row * Texels) + column) * 4;
                    pixels[i] = value;
                    pixels[i + 1] = value;
                    pixels[i + 2] = value;
                    pixels[i + 3] = value;
                }
            }

            _noise = CanvasBitmap.CreateFromBytes(device, pixels, Texels, Texels, DirectXPixelFormat.B8G8R8A8UIntNormalized);
            _cacheDevice = device;
            return _noise;
        }
    }

    // five octaves of value noise that wraps at the picture's edges, 0 to 1
    private static float Fbm(float x, float y)
    {
        float sum = 0, amplitude = 0.5f, total = 0;
        var period = Period;
        for (var octave = 0; octave < 5; octave++)
        {
            sum += Noise(x, y, period, 4243 + (octave * 101)) * amplitude;
            total += amplitude;
            x *= 2;
            y *= 2;
            period *= 2;
            amplitude *= 0.5f;
        }

        return sum / total;
    }

    private static float Noise(float x, float y, int period, int seed)
    {
        var x0 = (int) MathF.Floor(x);
        var y0 = (int) MathF.Floor(y);
        var fx = Smooth(x - x0);
        var fy = Smooth(y - y0);
        var x1 = (x0 + 1) % period;
        var y1 = (y0 + 1) % period;
        x0 %= period;
        y0 %= period;

        var top = Lerp(Hash(x0, y0, seed), Hash(x1, y0, seed), fx);
        var bottom = Lerp(Hash(x0, y1, seed), Hash(x1, y1, seed), fx);
        return Lerp(top, bottom, fy);
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - (2 * t));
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
