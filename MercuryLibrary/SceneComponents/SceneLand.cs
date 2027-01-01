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

    /// <summary>Textures on it that repeat, instead of <see cref="Ground"/>.</summary>
    public GroundSurface? Surface { get; set; }

    public RockSurface? Rock { get; set; }

    /// <summary>A sharper picture of a part of it.</summary>
    public GroundDetail? Detail { get; set; }

    /// <summary>A see-through picture over all of it, one copy from straight above, such as a brush stroke. It may change every frame.</summary>
    public TerrainImage? Overlay { get; set; }

    /// <summary>Where its north west corner is, at a height of 0.</summary>
    public Vector3 At { get; set; }

    public float PixelsPerTile { get; set; } = 48;

    /// <summary>Whether its picture was drawn by the map's tilted camera, as in <see cref="TerrainView.IsGroundTilted"/>.</summary>
    public bool IsGroundTilted { get; set; }

    /// <summary>How much slopes are lighter or darker by the way they face, 0 to 1.</summary>
    public float Shading { get; set; } = 1;

    /// <summary>Whether stones stand along the edges of high ground that falls away behind it, which couldn't be seen otherwise. It takes <see cref="Rock"/>.</summary>
    public bool HasStones { get; set; } = true;

    public bool IsShown { get; set; } = true;

    /// <summary>
    /// Whether the picture goes on without it until it's made, rather than wait for it. For land that's put in the scene before
    /// anybody gets near it, so that it's there when they do.
    /// </summary>
    public bool CanComeLater { get; set; }

    /// <summary>Where a line first meets the ground, as <see cref="SceneCamera.FromPicture"/> gives one. Null when it never does.</summary>
    public Vector3? Hit(Vector3 from, Vector3 way)
    {
        if (Heights is not { } heights || way == Vector3.Zero) return null;

        // long enough to go through all of it from anywhere
        var (low, high) = Box;
        var to = from + (Vector3.Normalize(way) * (Vector3.Distance(from, (low + high) / 2) + Vector3.Distance(low, high)));
        return heights.Hit(OnLand(from), OnLand(to)) is { } spot ? At + (new Vector3(spot.X, -spot.Z, spot.Y) / PixelsPerTile) : null;

        Vector3 OnLand(Vector3 x) => new Vector3(x.X - At.X, x.Z - At.Z, At.Y - x.Y) * PixelsPerTile;
    }

    // what it fits in, in the world
    internal (Vector3 Low, Vector3 High) Box => Heights is { } heights
        ? (At + (new Vector3(0, -heights.Depth, heights.Min * heights.UnitHeight) / PixelsPerTile), At + (new Vector3(heights.Width, 0, heights.Max * heights.UnitHeight) / PixelsPerTile))
        : (At, At);
}
