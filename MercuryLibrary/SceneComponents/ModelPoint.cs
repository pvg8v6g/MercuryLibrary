using System.Numerics;
using System.Runtime.InteropServices;

namespace MercuryLibrary.SceneComponents;

/// <summary>The numbers of the four bones that can hold a point.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct PointBones(byte First, byte Second, byte Third, byte Fourth);

/// <summary>
/// One corner of a <see cref="ModelFile"/>'s triangles, 68 bytes, laid out as the graphics card takes it.
/// </summary>
/// <param name="At">Its place at rest. X is east, Y is north and Z is up; a model faces south, -Y.</param>
/// <param name="Normal">Which way the surface faces there, one long.</param>
/// <param name="Tangent">Which way the picture's right is on the surface, one long. W is 1, or -1 where the picture is
/// mirrored: the bump picture's green points along cross(Normal, Tangent) * W.</param>
/// <param name="Spot">Its spot on the pictures, 0 to 1 from their top left. Beyond that they repeat.</param>
/// <param name="Weights">How much each of its bones holds it, 1 in all. All 0 without bones.</param>
/// <param name="Bones">Those bones.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct ModelPoint(Vector3 At, Vector3 Normal, Vector4 Tangent, Vector2 Spot, Vector4 Weights = default, PointBones Bones = default);
