namespace MercuryLibrary.TerrainComponents;

public enum TerrainViewMode
{
    // looking at the land from outside: turn round it, move over it and zoom
    Orbit,

    // standing on it, at eye height
    Walk,

    // straight on from the south with no perspective, at the angle the map is drawn at: the picture a game shows of it
    Game
}
