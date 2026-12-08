using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Darkness that lights push back, for night, caves and dark rooms. Put it in the canvas' Sprites where the darkness
/// goes: everything before it in the list is darkened.
///
/// It starts from the Ambient colour (white is no darkness at all, a dark blue is night) and adds in every picture in
/// Sprites with IsLight set, wherever they are in the list. The scene is then multiplied by that. A light can only
/// give back what the darkness took away, so at full strength it shows the scene as it looks in daylight, tinted by
/// the light's colour, and never brighter. How far a light reaches is just the size of its picture (a big soft circle
/// lights a big area).
///
/// The lights are also added straight onto the scene, at Glow times their opacity, where they are in the list, so a
/// flame still looks hot. With no light map in Sprites, a light is drawn the old way: with its own BlendMode at its
/// full opacity.
/// </summary>
public class LightMap : PictureBox
{
    #region Properties

    // the darkness where no light reaches; the scene is multiplied by it (white = none)
    public Color Ambient
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 255, 255, 255);

    // how much of each light is also added over the scene as a glow, 0 to 1 (0 only lifts the darkness)
    public float Glow
    {
        get;
        set => SetField(ref field, value);
    } = 0.2f;

    #endregion
}
