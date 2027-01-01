using System.Numerics;

namespace MercuryLibrary.SceneComponents;

/// <summary>The sun, or the moon, over a <see cref="Scene"/>.</summary>
/// <param name="To">The way towards it. It needn't be one long.</param>
public sealed record SceneSun(Vector3 To)
{
    /// <summary>From the top left and a little in front.</summary>
    public static SceneSun Usual { get; } = new(new Vector3(-0.62f, -0.42f, 0.85f));

    /// <summary>What the ground is multiplied with where something's shadow lies, as light.</summary>
    public Vector3 InShade { get; init; } = new(0.40f, 0.45f, 0.58f);

    /// <summary>How much of its shadows there is, 0 to 1. They fade as it sets and under clouds.</summary>
    public float Strength { get; init; } = 1;

    /// <summary>The sun whose shadows fall this way, in degrees from east to south, and are this long for everything that's 1 tall.</summary>
    public static SceneSun FromShadow(float direction, float length)
    {
        var way = direction * MathF.PI / 180;
        return new SceneSun(new Vector3(-MathF.Cos(way), MathF.Sin(way), 1 / MathF.Max(length, 0.01f)));
    }

    /// <summary>Whether things cast shadows.</summary>
    public bool HasShadows { get; init; } = true;
}
