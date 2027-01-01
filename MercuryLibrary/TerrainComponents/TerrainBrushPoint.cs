namespace MercuryLibrary.TerrainComponents;

public enum TerrainBrushAction
{
    // the left button went down: a stroke starts
    Pressed,

    // the pointer moved, in a stroke or not
    Moved,

    // the stroke ended
    Released
}

/// <summary>
/// What the brush of a <see cref="TerrainView"/> did and where. X and Y are map pixels from the land's north west corner,
/// Y counted along the map as it's drawn (the squash of a tilted camera left in), at the foot of the ground: its height
/// moves nothing. OnLand is false when the pointer isn't over any land, and the place means nothing then.
/// </summary>
public sealed record TerrainBrushPoint(TerrainBrushAction Action, float X, float Y, bool OnLand);
