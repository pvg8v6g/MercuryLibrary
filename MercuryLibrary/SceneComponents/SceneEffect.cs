using System.Numerics;
using MercuryLibrary.ImageComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>How a <see cref="SceneEffect"/> is put in the world.</summary>
public enum SceneEffectStance
{
    /// <summary>Upright as it was made, seen from the side the <see cref="SceneEffect.Turn"/> says. Circles made for the ground lie on it.</summary>
    Stands,

    /// <summary>Turned to the camera, as it looks on a flat canvas.</summary>
    FacesCamera,

    /// <summary>Laid on its back: what was up points north, turned by the <see cref="SceneEffect.Turn"/>. For one made as an upright picture.</summary>
    Lies
}

/// <summary>
/// An Effekseer effect in a <see cref="Scene"/>: what stands nearer hides it. The <see cref="EffekseerEffect"/> says which
/// file it is and plays and stops it, and its own turns, scale, speed and hidden parts count; its place on the canvas doesn't.
/// </summary>
public sealed class SceneEffect(EffekseerEffect effect)
{
    /// <summary>How many tiles one of an effect's own units is when nothing else is asked for.</summary>
    public const float UsualSize = 0.65f;

    public EffekseerEffect Effect { get; } = effect;

    public Vector3 At { get; set; }

    public SceneEffectStance Stance { get; set; }

    /// <summary>How far it's turned over the ground in radians, counterclockwise from above. It doesn't count for one that faces the camera.</summary>
    public float Turn { get; set; }

    /// <summary>How many tiles one of its own units is, before the effect's own scale.</summary>
    public float Size { get; set; } = UsualSize;

    /// <summary>How many tiles nearer to the camera it counts as being, so that whoever it's on doesn't cut through it.</summary>
    public float Nearer { get; set; }

    /// <summary>How many tiles before the ground or a wall its flat pictures start to fade out, so they don't end in a straight line there. 0 is not at all.</summary>
    public float Softness { get; set; } = 0.3f;

    /// <summary>Drawn over everything, whatever stands in front of it.</summary>
    public bool IsOnTop { get; set; }

    public bool IsShown { get; set; } = true;

    // its own axes (x right, y up, z to whoever looks at it) in the world, without its size
    internal Matrix4x4 InWorld(SceneCamera camera)
    {
        const float radians = MathF.PI / 180;
        var own = Matrix4x4.CreateRotationZ(-Effect.RotateZ * radians) * Matrix4x4.CreateRotationX(Effect.RotateX * radians) * Matrix4x4.CreateRotationY(Effect.RotateY * radians);
        var (right, up) = Stance switch
        {
            SceneEffectStance.FacesCamera => (camera.Right, camera.Up),
            SceneEffectStance.Stands => (Vector3.UnitX, Vector3.UnitZ),
            _ => (Vector3.UnitX, Vector3.UnitY)
        };
        var toward = Vector3.Cross(right, up);
        var stands = new Matrix4x4(right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0, toward.X, toward.Y, toward.Z, 0, 0, 0, 0, 1);
        if (Stance != SceneEffectStance.FacesCamera) stands *= Matrix4x4.CreateRotationZ(Turn);
        return own * stands * Matrix4x4.CreateTranslation(At);
    }
}
