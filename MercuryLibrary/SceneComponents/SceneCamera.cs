using System.Numerics;

namespace MercuryLibrary.SceneComponents;

/// <summary>Where a <see cref="Scene"/> is seen from. Without an <see cref="Opening"/> there's no perspective: a tile is as big far away as near.</summary>
/// <param name="Middle">The spot in the middle of the view.</param>
/// <param name="Tall">How many tiles there are from the view's bottom to its top, measured upright to the camera.</param>
public sealed record SceneCamera(Vector3 Middle, float Tall)
{
    /// <summary>How many degrees it looks down: 0 is level, 90 straight from above.</summary>
    public float Tilt { get; init; } = 30;

    /// <summary>How many degrees it's turned, counterclockwise from above. 0 looks north.</summary>
    public float Turn { get; init; }

    /// <summary>How many degrees it sees from bottom to top, for some perspective. 0 is none.</summary>
    public float Opening { get; init; }

    /// <summary>From what it looks at towards itself, one long.</summary>
    public Vector3 ToEye => Turned(new Vector3(0, -MathF.Cos(Radians(Tilt)), MathF.Sin(Radians(Tilt))));

    public Vector3 Up => Turned(new Vector3(0, MathF.Sin(Radians(Tilt)), MathF.Cos(Radians(Tilt))));

    public Vector3 Right => Turned(Vector3.UnitX);

    /// <summary>The world as the camera has it: x right, y up, looking along -z.</summary>
    public Matrix4x4 View => Matrix4x4.CreateLookAt(Middle + (ToEye * Away), Middle, Up);

    /// <summary>The camera's world on the picture, which is this many times as wide as it's tall.</summary>
    public Matrix4x4 Lens(float aspect) => Opening > 0
        ? Matrix4x4.CreatePerspectiveFieldOfView(Radians(Opening), aspect, MathF.Max(0.1f, Away * 0.02f), Away + Reach)
        : Matrix4x4.CreateOrthographic(Tall * aspect, Tall, 1, Away + Reach);

    public Matrix4x4 ViewLens(float aspect) => View * Lens(aspect);

    /// <summary>Where a spot of the world is on a picture of this size, from its top left.</summary>
    public Vector2 ToPicture(Vector3 spot, float width, float height)
    {
        var at = Vector4.Transform(new Vector4(spot, 1), ViewLens(width / height));
        return new Vector2(((at.X / at.W) + 1) / 2 * width, (1 - (at.Y / at.W)) / 2 * height);
    }

    /// <summary>How far a picture of this height has moved over the world, in its pixels from its top left: what weather and fog on a flat canvas are scrolled by to stay put.</summary>
    public Vector2 Scroll(float height) => new Vector2(Vector3.Dot(Middle, Right), -Vector3.Dot(Middle, Up)) * (height / Tall);

    /// <summary>What lies under a spot of the picture: where the look starts and which way it goes, one long.</summary>
    public (Vector3 From, Vector3 Way) FromPicture(Vector2 spot, float width, float height)
    {
        Matrix4x4.Invert(ViewLens(width / height), out var back);
        var (x, y) = ((spot.X / width * 2) - 1, 1 - (spot.Y / height * 2));
        var (near, far) = (Vector4.Transform(new Vector4(x, y, 0, 1), back), Vector4.Transform(new Vector4(x, y, 1, 1), back));
        var from = new Vector3(near.X, near.Y, near.Z) / near.W;
        return (from, Vector3.Normalize((new Vector3(far.X, far.Y, far.Z) / far.W) - from));
    }

    // far enough for high land in front, which has to be in the picture as well
    private float Away => Opening > 0 ? Tall / 2 / MathF.Tan(Radians(Opening) / 2) : Room;

    private float Reach => Room;

    // how far along the look land this much higher or lower than the middle can be and still be in the picture. Looking along the
    // ground there's no end to it
    private float Room
    {
        get
        {
            const float highest = 40;
            var tilt = Radians(Math.Clamp(MathF.Abs(Tilt), 10, 90));
            return MathF.Max(60, MathF.Max(Tall * 2, (Tall / 2 / MathF.Tan(tilt)) + (highest / MathF.Sin(tilt))));
        }
    }

    private Vector3 Turned(Vector3 v) => Turn == 0 ? v : Vector3.Transform(v, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Radians(Turn)));

    private static float Radians(float degrees) => degrees * MathF.PI / 180;
}
