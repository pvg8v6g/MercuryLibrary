using MercuryLibrary.ImageComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>Shows a <see cref="Scene"/> over the whole of a canvas. Sprites before it are covered, those after it lie on top.</summary>
public sealed class ScenePicture(Scene scene) : PictureBox
{
    public Scene Scene { get; } = scene;
}
