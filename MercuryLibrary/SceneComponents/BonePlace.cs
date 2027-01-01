using System.Numerics;
using System.Runtime.InteropServices;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// Where a bone is, counted from its parent bone (or from the model's own middle when it has none): first its size, then
/// its turn, then its place.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct BonePlace(Vector3 At, Quaternion Turn, Vector3 Size)
{
    public static BonePlace None { get; } = new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    public Matrix4x4 ToMatrix() => Matrix4x4.CreateScale(Size) * Matrix4x4.CreateFromQuaternion(Turn) * Matrix4x4.CreateTranslation(At);

    /// <summary>Takes a matrix apart. One that leans or is squashed beyond use is refused.</summary>
    public static BonePlace FromMatrix(Matrix4x4 matrix) => Matrix4x4.Decompose(matrix, out var size, out var turn, out var at)
        ? new BonePlace(at, Quaternion.Normalize(turn), size)
        : throw new ArgumentException("The matrix has no place, turn and size of its own.", nameof(matrix));

    /// <summary>A place on the way from one to the other, 0 to 1. Turns go the short way round.</summary>
    public static BonePlace Between(in BonePlace a, in BonePlace b, float t) =>
        new(Vector3.Lerp(a.At, b.At, t), Quaternion.Slerp(a.Turn, b.Turn, t), Vector3.Lerp(a.Size, b.Size, t));
}
