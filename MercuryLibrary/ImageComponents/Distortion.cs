using Windows.Foundation;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Bends whatever the canvas has drawn under it, like looking through moving glass. Put one in the canvas' Sprites
/// like any picture: everything before it in the list is bent, everything after it is drawn on top untouched, so its
/// place in the list (its Z order) decides what it distorts. See <see cref="Shockwave"/> and <see cref="HeatHaze"/>.
/// </summary>
public abstract class Distortion : PictureBox
{
    // how far, in pixels, the strongest part pulls the picture
    public float Strength
    {
        get;
        set => SetField(ref field, value);
    } = 8.0f;

    // the part of the canvas it bends
    internal abstract Rect Area { get; }

    // the displacement map over the area: red moves the picture across, green up and down, 128 doesn't move it.
    // An optional glow (premultiplied white) is laid over the bent area. Seconds is the canvas' running time
    internal abstract DistortionMap BuildMap(double seconds);

    // a map this many texels across: about one per two canvas pixels, never more than the cap
    protected static int Texels(double size, int cap = 256) => (int) Math.Clamp(Math.Ceiling(size / 2.0), 8, cap);

    protected static byte Channel(double offset) => (byte) Math.Clamp(Math.Round(128 + (offset * 127)), 0, 255);
}

internal sealed record DistortionMap(byte[] Pixels, int Width, int Height, byte[]? Glow);

/// <summary>
/// A ring that bends the picture as it passes, the shockwave of a blast or a force push. X and Y are its middle;
/// grow the radius each update and lower the strength to make it spread out and fade away.
/// </summary>
public class Shockwave : Distortion
{
    // from the middle to the middle of the ring, in pixels
    public float Radius
    {
        get;
        set => SetField(ref field, value);
    }

    // how wide the ring is, in pixels
    public float Thickness
    {
        get;
        set => SetField(ref field, value);
    } = 24.0f;

    // 0 to 1: a light edge on the ring
    public float Glow
    {
        get;
        set => SetField(ref field, value);
    }

    private double Reach => Radius + (Thickness / 2.0) + 2.0;

    internal override Rect Area => new(X - Reach, Y - Reach, Reach * 2.0, Reach * 2.0);

    internal override DistortionMap BuildMap(double seconds)
    {
        var size = Reach * 2.0;
        var texels = Texels(size);
        var pixels = new byte[texels * texels * 4];
        var glow = Glow > 0 ? new byte[texels * texels * 4] : null;
        var half = Math.Max(Thickness / 2.0, 0.5);
        var light = Math.Clamp(Glow, 0.0f, 1.0f);

        for (var row = 0; row < texels; row++)
        {
            for (var column = 0; column < texels; column++)
            {
                var i = ((row * texels) + column) * 4;
                var x = (((column + 0.5) / texels) - 0.5) * size;
                var y = (((row + 0.5) / texels) - 0.5) * size;
                var distance = Math.Sqrt((x * x) + (y * y));

                // across the ring -1 is its inside edge, 1 its outside edge. The ring is a bump of glass: the
                // picture is pushed away from its middle line, which bends it like a lens
                var across = (distance - Radius) / half;
                var push = Math.Abs(across) < 1.0 && distance > 0.0001 ? -Math.Sin(Math.PI * across) : 0.0;
                pixels[i] = 128;
                pixels[i + 1] = Channel(y / Math.Max(distance, 0.0001) * push);
                pixels[i + 2] = Channel(x / Math.Max(distance, 0.0001) * push);
                pixels[i + 3] = 255;

                if (glow is null || Math.Abs(across) >= 1.0) continue;

                var crest = Math.Cos(Math.PI * across / 2.0);
                var alpha = (byte) Math.Clamp(Math.Round(crest * crest * light * 255), 0, 255);
                glow[i] = glow[i + 1] = glow[i + 2] = glow[i + 3] = alpha;
            }
        }

        return new DistortionMap(pixels, texels, texels, glow);
    }
}

/// <summary>
/// Air shimmering over heat: lava, a fire, hot sand. X and Y are the area's top left. It moves on its own, the
/// shimmer rising at the speed, and fades out toward its edges over the feather.
/// </summary>
public class HeatHaze : Distortion
{
    public HeatHaze()
    {
        Strength = 3.0f;
    }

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

    // the size of one ripple, in pixels
    public float Scale
    {
        get;
        set => SetField(ref field, value);
    } = 32.0f;

    // how fast the shimmer rises, in pixels a second
    public float Speed
    {
        get;
        set => SetField(ref field, value);
    } = 40.0f;

    // how far in from the edges it takes to reach full strength, in pixels
    public float Feather
    {
        get;
        set => SetField(ref field, value);
    } = 16.0f;

    internal override Rect Area => new(X, Y, Math.Max(Width, 0), Math.Max(Height, 0));

    internal override DistortionMap BuildMap(double seconds)
    {
        var width = Math.Max(Width, 1.0);
        var height = Math.Max(Height, 1.0);
        var columns = Texels(width);
        var rows = Texels(height);
        var pixels = new byte[columns * rows * 4];
        var scale = Math.Max(Scale, 2.0);
        var rise = seconds * Speed;
        var feather = Math.Max(Feather, 0.0001);

        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var i = ((row * columns) + column) * 4;

                // in canvas pixels, so the ripples keep their size however big the area is
                var x = (column + 0.5) / columns * width;
                var y = (row + 0.5) / rows * height;

                // two waves rising and folding into each other: mostly a sideways wobble, a little up and down
                var wave = (2.0 * Math.PI * (y + rise) / scale) + (1.3 * Math.Sin((2.0 * Math.PI * x / (scale * 1.7)) + (seconds * 0.7)));
                var across = Math.Sin(wave);
                var along = 0.4 * Math.Cos((2.0 * Math.PI * (y + rise) / (scale * 0.8)) + (x / scale));

                // weaker toward the edges so it melts into the picture around it
                var edge = Math.Min(Math.Min(x, width - x), Math.Min(y, height - y)) / feather;
                var fade = Math.Clamp(edge, 0.0, 1.0);
                fade = fade * fade * (3.0 - (2.0 * fade));

                pixels[i] = 128;
                pixels[i + 1] = Channel(along * fade);
                pixels[i + 2] = Channel(across * fade);
                pixels[i + 3] = 255;
            }
        }

        return new DistortionMap(pixels, columns, rows, null);
    }
}
