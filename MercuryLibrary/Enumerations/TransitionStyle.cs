namespace MercuryLibrary.Enumerations;

/// <summary>
/// How a ScreenTransition takes the screen away. Every one starts from the transition's point and ends on black.
/// </summary>
public enum TransitionStyle
{
    // the screen cracks out from the point, then breaks into shards that fall away
    Shatter,

    // a bright yellow lens flare blooms at the point and the screen zooms into it
    SunFlare,

    // the screen twists around the point, faster near the middle, and is drawn into it
    Swirl,

    // big square pixels spread out from the point and grow until the screen is gone
    Mosaic,

    // the screen rushes into the point in a blur
    ZoomBlur,

    // a bright cut flashes through the point and the two halves slide apart
    Slash,

    // black ink spreads from the point with a wobbling edge and splashes
    InkBleed,

    // a plain fade to black
    Fade
}
