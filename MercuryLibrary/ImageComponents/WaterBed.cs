using System.Numerics;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// How the water recolours everything under it (the ground, props lying on it) before its own Tint, so sand, dirt and rock
/// all look like they belong under the same water. The pictures themselves never change: when the water drains, what it
/// leaves keeps this look while it's wet and goes back to its own colours as it dries. The defaults change nothing.
/// </summary>
public sealed record WaterBed
{
    public static WaterBed None { get; } = new();

    // the colour everything is turned towards, degrees round the colour wheel: 0 red, 60 yellow, 120 green, 180 teal, 240 blue
    public float Hue { get; init; }

    // how far it's turned: 0 keeps its own colours, 1 leaves only their light and dark in the one hue
    public float HueStrength { get; init; }

    // 1 is as it is, 0 grey, 2 twice as strong
    public float Saturation { get; init; } = 1.0f;

    // 1 is as it is, 0 flat, 2 twice as much
    public float Contrast { get; init; } = 1.0f;

    // 1 is as it is, 0 black, 2 twice as bright
    public float Brightness { get; init; } = 1.0f;

    // the hue as a colour as light as white, which the shaders multiply a pixel's lightness by
    internal Vector3 Tone
    {
        get
        {
            var h = ((Hue % 360.0f) + 360.0f) % 360.0f / 60.0f;
            var rgb = new Vector3(Math.Clamp(MathF.Abs(h - 3.0f) - 1.0f, 0.0f, 1.0f), Math.Clamp(2.0f - MathF.Abs(h - 2.0f), 0.0f, 1.0f),
                Math.Clamp(2.0f - MathF.Abs(h - 4.0f), 0.0f, 1.0f));

            // a little of the other colours is left in, or a hue on its own is as loud as neon
            rgb = Vector3.Lerp(rgb, Vector3.One, 0.12f);
            return rgb / Vector3.Dot(rgb, new Vector3(0.2126f, 0.7152f, 0.0722f));
        }
    }

    // sets the look's numbers for a shader that includes WaterBed.hlsli
    internal void Apply(IDictionary<string, object> properties)
    {
        properties["BedTone"] = Tone;
        properties["BedHueStrength"] = Math.Clamp(HueStrength, 0.0f, 1.0f);
        properties["BedSaturation"] = Math.Max(Saturation, 0.0f);
        properties["BedContrast"] = Math.Max(Contrast, 0.0f);
        properties["BedBrightness"] = Math.Max(Brightness, 0.0f);
    }
}
