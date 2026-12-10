namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Which part of a picture shows when it's cut at its <see cref="PictureBox.Waterline"/>.
/// </summary>
public enum WaterlineSide
{
    // the part above the surface: a wader or swimmer drawn over the water
    Above,

    // the part under the surface: a copy drawn before the Water, which tints and bends it
    Below
}
