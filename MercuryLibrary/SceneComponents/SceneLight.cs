using System.Numerics;
using MercuryLibrary.ImageComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// A lamp, a torch or a fire in a <see cref="Scene"/>. The <see cref="PointLight"/> says what it's like, and everything on it
/// means what it does on a flat canvas, except for where it is: its colour, reach, softness, flicker, cone and whether it
/// casts shadows. It lights whatever is near it in the world, and what stands in its way leaves a shadow.
/// </summary>
public sealed class SceneLight(PointLight light)
{
    public PointLight Light => light;

    /// <summary>Where its flame is.</summary>
    public Vector3 At { get; set; }

    /// <summary>What its radius is measured in.</summary>
    public float PixelsPerTile { get; set; } = 48;

    /// <summary>Whoever holds it, or the lamp it's in. They don't stand in its way.</summary>
    public SceneModel? Carrier { get; set; }

    public bool IsShown { get; set; } = true;

    /// <summary>How many tiles it reaches.</summary>
    public float Reach => MathF.Max(light.Radius, 1) / PixelsPerTile;
}
