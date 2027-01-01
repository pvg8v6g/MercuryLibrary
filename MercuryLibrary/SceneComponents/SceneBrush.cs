using System.Numerics;

namespace MercuryLibrary.SceneComponents;

/// <summary>A ring on the land of a <see cref="Scene"/> that follows the ground, to show where a brush paints. It goes on over the edge of one land into the next.</summary>
/// <param name="At">Its middle in the world, x east and y north.</param>
/// <param name="Size">How many tiles it's across.</param>
public readonly record struct SceneBrush(Vector2 At, float Size);
