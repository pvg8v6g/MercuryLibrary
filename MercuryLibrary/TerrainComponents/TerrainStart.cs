namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// Where a <see cref="TerrainView"/> starts looking at land. X and Y are map pixels from the land's north west corner, like a
/// <see cref="TerrainBrushPoint"/>'s, and Size is about how many map pixels there are from the top of the view to the bottom.
/// </summary>
public sealed record TerrainStart(float X, float Y, float Size);
