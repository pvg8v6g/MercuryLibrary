using System.Numerics;
using MercuryLibrary.ImageComponents;
using Windows.Foundation;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// A flat picture standing in a <see cref="Scene"/>, always turned to the camera: smoke over a chimney, steam, a bolt of
/// lightning, a sheet of an animation, a balloon over somebody's head. What's nearer hides it, and it fades out where it
/// meets something. Its place on the canvas is set by the scene.
/// </summary>
/// <param name="picture">
/// What's on it: one that's drawn from code, or one with an <see cref="PictureBox.ImagePath"/>, whose Viewport, Opacity, Rotate,
/// colours and tint all count. Change them at any time. One with a blend mode that brightens (linear or colour dodge, screen, lighten)
/// is added to what's behind it; the other blend modes do nothing here.
/// </param>
/// <param name="area">
/// What to show of it, in its own pixels around the spot the picture is at. An image fills it: for a balloon 48 pixels wide and
/// tall that stands on its spot that's (-24, -48, 48, 48).
/// </param>
public sealed class SceneCard(PictureBox picture, Rect area)
{
    public PictureBox Picture => picture;

    public Rect Area { get; set; } = area;

    /// <summary>Where the spot the picture is at stands in the world.</summary>
    public Vector3 At { get; set; }

    public float PixelsPerTile { get; set; } = 48;

    /// <summary>How many tiles nearer to the camera it counts as being.</summary>
    public float Nearer { get; set; }

    /// <summary>How many tiles before the ground or a wall it starts to fade out. 0 is not at all.</summary>
    public float Softness { get; set; } = 0.5f;

    /// <summary>
    /// Whether what's below its spot lies on the ground towards the camera instead of going into it: mist that spreads over
    /// water, or dust around somebody's feet.
    /// </summary>
    public bool IsOnGround { get; set; }

    /// <summary>Whether it gets dark at night. What shines by itself doesn't.</summary>
    public bool IsLit { get; set; } = true;

    public bool IsShown { get; set; } = true;

    // how much bigger it is than its area, for a picture that's turned or stretched beyond it
    internal Vector2 Grown { get; set; } = Vector2.One;

    // along what it stands when that isn't across the view, one tile of it as wide as a tile looks
    internal Vector3? Along { get; set; }
}
