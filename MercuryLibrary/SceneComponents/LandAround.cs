using System.Numerics;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// A land together with the lands that lie against it, as far as they matter to it: slopes and the stones along cliffs go on
/// over the border as if it weren't there. Places are in the land's own map pixels from its north west corner, also outside it.
/// </summary>
internal sealed class LandAround
{
    /// <summary>How many tiles of its neighbours count.</summary>
    public const float Reach = 1.5f;

    // a neighbour, and where its corner lies from the land's own: east, up and south
    private readonly record struct Beside(SceneLand Land, TerrainHeights Heights, TerrainImage? Cover, Vector3 Corner);

    private readonly Beside[] _beside;
    private readonly Vector2 _size;
    private readonly float _reach;

    /// <param name="land">The land, which has heights.</param>
    /// <param name="lands">All the lands there are.</param>
    public LandAround(SceneLand land, IEnumerable<SceneLand> lands)
    {
        (Heights, Cover, Tile) = (land.Heights!, land.Rock?.Cover, land.PixelsPerTile);
        Origin = new Vector2(land.At.X, -land.At.Y);
        (_size, _reach) = (new Vector2(Heights.Width, Heights.Depth), Reach * Tile);
        _beside =
        [
            .. lands.Where(x => !ReferenceEquals(x, land) && x.Heights is not null && x.PixelsPerTile.Equals(Tile))
                .Select(x => new Beside(x, x.Heights!, x.Rock?.Cover, new Vector3(x.At.X - land.At.X, x.At.Z - land.At.Z, land.At.Y - x.At.Y) * Tile))
                .Where(x => x.Corner.X < _size.X + _reach && x.Corner.Z < _size.Y + _reach && x.Corner.X + x.Heights.Width > -_reach && x.Corner.Z + x.Heights.Depth > -_reach)
        ];
    }

    public TerrainHeights Heights { get; }

    public TerrainImage? Cover { get; }

    public float Tile { get; }

    /// <summary>Where its corner is in the world, in tiles going east and south.</summary>
    public Vector2 Origin { get; }

    public bool HasNeighbours => _beside.Length > 0;

    /// <summary>How high the ground is, NaN where there's none.</summary>
    public float GroundAt(float x, float z)
    {
        if (Heights.GroundAt(x, z) is var own && !float.IsNaN(own)) return own;

        foreach (var (_, heights, _, corner) in _beside)
            if (heights.GroundAt(x - corner.X, z - corner.Z) is var high && !float.IsNaN(high)) return high + corner.Y;
        return float.NaN;
    }

    public bool IsRock(float x, float z)
    {
        if (IsIn(Heights, x, z)) return IsRockOn(Heights, Cover, x, z);

        foreach (var (_, heights, cover, corner) in _beside)
            if (IsIn(heights, x - corner.X, z - corner.Z)) return IsRockOn(heights, cover, x - corner.X, z - corner.Z);
        return false;
    }

    /// <summary>Whether the land would come out the same with these neighbours: it's asked with every frame, so it only looks closer at what's new.</summary>
    public bool IsSameAs(LandAround other)
    {
        if (!ReferenceEquals(Heights, other.Heights) || _beside.Length != other._beside.Length) return false;

        // in any order, and a world that's moved as a whole is still the same
        foreach (var mine in _beside)
        {
            var its = Array.Find(other._beside, x => ReferenceEquals(x.Land, mine.Land));
            if (its.Land is null || Vector3.DistanceSquared(mine.Corner, its.Corner) > 0.0001f || (!ReferenceEquals(mine.Heights, its.Heights) && !IsSameStrip(mine, its.Heights))) return false;
        }

        return true;
    }

    // a neighbour changed, but not near here
    private bool IsSameStrip(Beside mine, TerrainHeights its)
    {
        var heights = mine.Heights;
        if (heights.Columns != its.Columns || heights.Rows != its.Rows || !heights.ColumnSpacing.Equals(its.ColumnSpacing) || !heights.RowSpacing.Equals(its.RowSpacing) || !heights.UnitHeight.Equals(its.UnitHeight)) return false;

        var (left, right) = Near(mine.Corner.X, _size.X, heights.ColumnSpacing, heights.Columns);
        var (top, bottom) = Near(mine.Corner.Z, _size.Y, heights.RowSpacing, heights.Rows);
        for (var row = top; row <= bottom; row++)
        for (var column = left; column <= right; column++)
            if (!heights[column, row].Equals(its[column, row])) return false;
        return true;

        (int First, int Last) Near(float corner, float size, float spacing, int count) =>
            (Math.Clamp((int) MathF.Floor((-_reach - corner) / spacing), 0, count - 1), Math.Clamp((int) MathF.Ceiling((size + _reach - corner) / spacing), 0, count - 1));
    }

    private static bool IsIn(TerrainHeights heights, float x, float z) => x >= 0 && z >= 0 && x <= heights.Width && z <= heights.Depth;

    private static bool IsRockOn(TerrainHeights heights, TerrainImage? cover, float x, float z)
    {
        if (cover is null) return false;

        var (column, row) = (Math.Min((int) (x / heights.Width * cover.Width), cover.Width - 1), Math.Min((int) (z / heights.Depth * cover.Height), cover.Height - 1));
        return cover.Pixels[((row * cover.Width) + column) * 4] > 100;
    }
}
