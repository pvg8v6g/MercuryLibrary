using System.Numerics;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// The ground of a <see cref="SceneLand"/> as textures that repeat, each with a share of every spot. It's sharp however near
/// it is and takes far less room than one big picture, and painting it only changes the shares.
/// </summary>
/// <param name="Textures">Up to <see cref="MostTextures"/>, best all the same size. Give every land the same list, so there's only one of each on the graphics card.</param>
/// <param name="Shares">How much of each there is, one copy over all the land. The first picture's red, green, blue and alpha are the
/// first four textures, a second picture's the next four. At every spot they should add up to 1.</param>
public sealed record GroundSurface(IReadOnlyList<TerrainImage> Textures, IReadOnlyList<TerrainImage> Shares)
{
    public const int MostTextures = 8;

    /// <summary>How many tiles one repeat covers.</summary>
    public float RepeatSize { get; init; } = 5.25f;

    /// <summary>Where in the world a repeat starts, x east and y north. The textures run on from one land into the next.</summary>
    public Vector2 Origin { get; init; }
}
