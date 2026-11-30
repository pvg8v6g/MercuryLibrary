namespace MercuryLibrary.ImageComponents;

/// <summary>
/// What an EffekseerEffect does with the parts made to cover the whole screen: a sprite sized 100 or more, such as a
/// dim behind the effect or a full-screen flash. Those suit an effect drawn at its own size, but shrink into a box
/// round it when it's drawn smaller.
/// </summary>
public enum EffekseerScreenParts
{
    // drawn as the effect was made, growing and shrinking with it
    AsMade = 0,

    // left out
    Hidden = 1,

    // always drawn across the whole canvas, whatever the effect's size and position
    FullScreen = 2
}
