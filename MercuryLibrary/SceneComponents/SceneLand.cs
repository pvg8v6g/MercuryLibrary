using System.Numerics;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>A stretch of land in a <see cref="Scene"/>, made of what a <see cref="TerrainView"/> shows.</summary>
public sealed class SceneLand
{
    /// <summary>Its shape. It's measured in map pixels, see <see cref="PixelsPerTile"/>.</summary>
    public TerrainHeights? Heights { get; set; }

    /// <summary>The picture on it, one copy over all of it.</summary>
    public TerrainImage? Ground { get; set; }

    public RockSurface? Rock { get; set; }

    /// <summary>A sharper picture of a part of it.</summary>
    public GroundDetail? Detail { get; set; }

    /// <summary>Where its north west corner is, at a height of 0.</summary>
    public Vector3 At { get; set; }

    public float PixelsPerTile { get; set; } = 48;

    /// <summary>Whether its picture was drawn by the map's tilted camera, as in <see cref="TerrainView.IsGroundTilted"/>.</summary>
    public bool IsGroundTilted { get; set; }

    /// <summary>How much slopes are lighter or darker by the way they face, 0 to 1.</summary>
    public float Shading { get; set; } = 1;

    public bool IsShown { get; set; } = true;

    // what it fits in, in the world
    internal (Vector3 Low, Vector3 High) Box => Heights is { } heights
        ? (At + (new Vector3(0, -heights.Depth, heights.Min * heights.UnitHeight) / PixelsPerTile), At + (new Vector3(heights.Width, 0, heights.Max * heights.UnitHeight) / PixelsPerTile))
        : (At, At);
}
