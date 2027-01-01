using System.Numerics;

namespace MercuryLibrary.SceneComponents;

/// <summary>A stretch of a <see cref="ModelFile"/>'s triangles that share their pictures.</summary>
/// <param name="Name">What it's called, so a game can hide it or swap its pictures.</param>
/// <param name="FirstCorner">Where it starts in <see cref="ModelFile.Corners"/>.</param>
/// <param name="CornerCount">How many corners it has, three to a triangle.</param>
public sealed record ModelPart(string Name, int FirstCorner, int CornerCount)
{
    /// <summary>The colour picture's file, counted from the model's own folder. Empty leaves it <see cref="Colour"/>.</summary>
    public string Colours { get; init; } = string.Empty;

    /// <summary>The bump picture's file (a normal map, green up), from the model's folder. Empty is smooth.</summary>
    public string Bumps { get; init; } = string.Empty;

    /// <summary>What the colour picture is multiplied with, 0 to 1 each.</summary>
    public Vector4 Colour { get; init; } = Vector4.One;

    /// <summary>Whether the see-through spots of its colour picture are holes, as between leaves.</summary>
    public bool HasHoles { get; init; }

    /// <summary>Whether it's also seen from behind, as a leaf or a flag.</summary>
    public bool IsTwoSided { get; init; }
}
