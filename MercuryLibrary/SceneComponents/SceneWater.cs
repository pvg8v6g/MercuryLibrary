using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.TerrainComponents;
using Windows.Foundation;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// Water in a <see cref="Scene"/>: a <see cref="Water"/> with the same look it has on a flat canvas, its surface standing in
/// the world at its bodies' levels. The land below the surface is its bed, and whoever stands in it is under water as far as
/// they are.
///
/// The <see cref="Water"/> measures in the pixels of the picture it would be on a flat canvas, where the ground is seen from
/// the side: <see cref="Flat"/> as tall as the map. What's here takes places in the world instead, so give it its regions
/// with <see cref="SetRegions"/> and its splashes with <see cref="Splash"/>.
/// </summary>
public sealed class SceneWater(Water water)
{
    /// <summary>How tall ground looks for every pixel it goes south, with the camera 30 degrees down.</summary>
    public const float UsualFlat = 0.5f;

    public Water Water => water;

    /// <summary>Where its north west corner is, at level 0.</summary>
    public Vector3 At { get; set; }

    public float PixelsPerTile { get; set; } = 48;

    /// <summary>How many tiles there are from one level to the next.</summary>
    public float TilesPerLevel { get; set; } = 5;

    public float Flat { get; init; } = UsualFlat;

    /// <summary>Whether its bed is the land in the scene. Otherwise it lies on top of flat land, as deep as its regions say.</summary>
    public bool IsFloorSeen { get; set; } = true;

    public bool IsShown { get; set; } = true;

    /// <summary>Whether its bigger splashes throw up drops.</summary>
    public bool HasSpray { get; set; } = true;

    /// <summary>Where the water can be: regions in map pixels from its corner, on a map of this size. Their flow is how fast it looks.</summary>
    public void SetRegions(IEnumerable<WaterRegion> regions, float width, float height)
    {
        (water.Width, water.Height) = (width, height * Flat);
        water.Regions = [.. regions.Select(x => x with { Bounds = new Rect(x.Bounds.X, x.Bounds.Y * Flat, x.Bounds.Width, x.Bounds.Height * Flat), Outline = x.Outline?.Select(p => p with { Y = p.Y * Flat }).ToArray() })];
    }

    /// <summary>The land it's on, for how deep it is and where its waves go. The land's corner has to be the water's.</summary>
    public void SetGround(TerrainHeights heights)
    {
        const int step = 4;
        var (columns, rows) = ((int) MathF.Ceiling(water.Width / step), (int) MathF.Ceiling(water.Height / step));
        if (columns <= 0 || rows <= 0) return;

        var levels = new float[columns * rows];
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
            levels[(row * columns) + column] = heights.GroundAt((column + 0.5f) * step, (row + 0.5f) * step / Flat) / PixelsPerTile / TilesPerLevel;
        water.Heights = new SceneHeights(columns, rows, levels);
    }

    /// <summary>Works out now what it takes to show it, on whatever thread this is, instead of when it first comes into view.</summary>
    public void Ready() => Water.Shown(0);

    /// <summary>How high the surface is at a spot of the world, in tiles. None where there's no water, not even under the ground.</summary>
    public float? SurfaceAt(float x, float y) => water.SurfaceAt(InWater(x, y).X, InWater(x, y).Y) is { } level ? At.Z + (level * TilesPerLevel) : null;

    /// <summary>Which way the water runs there and how fast, in tiles a second.</summary>
    public Vector2 FlowAt(float x, float y)
    {
        var at = InWater(x, y);
        var flow = water.FlowAt(at.X, at.Y);
        return new Vector2(flow.X, -flow.Y / Flat) / PixelsPerTile;
    }

    /// <summary>Rings around a spot of the world, see <see cref="ImageComponents.Water.Splash"/>.</summary>
    public bool Splash(float x, float y, float size = 1) => water.Splash(InWater(x, y).X, InWater(x, y).Y, size);

    /// <summary>Somebody standing or moving in it, this many tiles wide at the surface, see <see cref="ImageComponents.Water.SetContact"/>.</summary>
    public void SetContact(object key, float x, float y, float width)
    {
        var (at, wide) = (InWater(x, y), width * PixelsPerTile);
        water.SetContact(key, at.X, at.Y + (wide / 2 * Water.ContactSquash), wide);
    }

    // what comes down into it at a spot of the world, this many tiles wide
    internal void Chop(object key, Vector3 at, float width, float strength)
    {
        if (strength <= 0) water.RemoveChop(key);
        else water.SetChop(key, InWater(at.X, at.Y).X, InWater(at.X, at.Y).Y, width * PixelsPerTile, strength);
    }

    public void RemoveContact(object key) => water.RemoveContact(key);

    private Vector2 InWater(float x, float y) => new Vector2(x - At.X, (At.Y - y) * Flat) * PixelsPerTile;
}
