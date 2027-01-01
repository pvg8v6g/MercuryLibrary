using System.Numerics;
using MercuryLibrary.ImageComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// A 3D scene: land, models and effects that stand in one world and hide each other as they should. Lengths are in tiles,
/// X is east, Y is north and Z is up. A <see cref="ScenePicture"/> shows it among a canvas' other sprites.
/// </summary>
public sealed class Scene
{
    public SceneCamera Camera { get; set; } = new(Vector3.Zero, 11.8125f);

    public SceneSun Sun { get; set; } = SceneSun.Usual;

    /// <summary>What's seen where there's nothing, 0 to 1 each.</summary>
    public Vector4 Sky { get; set; } = new(0, 0, 0, 1);

    public SceneList<SceneLand> Lands { get; } = new();

    public SceneList<SceneWater> Waters { get; } = new();

    public SceneList<SceneWaterfall> Waterfalls { get; } = new();

    public SceneList<SceneModel> Models { get; } = new();

    public SceneList<SceneEffect> Effects { get; } = new();

    public SceneList<SceneCard> Cards { get; } = new();

    public SceneList<SceneLight> Lights { get; } = new();

    /// <summary>
    /// Told after every frame how long the drawing thread took for each part of it, to find out what a slow one was about: null
    /// measures nothing. A part that has to wait for the graphics card has that time in it. It's called on the drawing thread.
    /// </summary>
    public Action<IReadOnlyList<(string Part, double Milliseconds)>>? Timed { get; set; }

    /// <summary>Image files that <see cref="Cards"/> are going to need, read now so that they're there at once when one shows.</summary>
    public IReadOnlyCollection<string> ReadyImages { get; set; } = [];

    /// <summary>
    /// The darkness at night or in a cave, which the <see cref="Lights"/> push back: its Ambient and Glow mean what they do on a
    /// flat canvas. Effects shine through it. Without one everything is as it is by day, and lights are added to that.
    /// </summary>
    public LightMap? Darkness { get; set; }

    /// <summary>Fog over all of it, which gets dark at night and light around lamps. It stays where it is as the camera moves.</summary>
    public Fog? Fog { get; set; }

    /// <summary>The ring of a brush on the land. None without.</summary>
    public SceneBrush? Brush { get; set; }

    /// <summary>How wide the dark lines around models are, in tiles. 0 leaves them out.</summary>
    public float LineWidth { get; set; } = 0.0087f;

    /// <summary>How much the models' bump pictures show, 0 to 1.</summary>
    public float Bumpiness { get; set; } = 0.6f;
}
