using MercuryLibrary.Enumerations;
using Windows.UI;

namespace MercuryLibrary.SceneComponents;

/// <summary>A colour laid over a <see cref="SceneModel"/>.</summary>
/// <param name="Colour">The colour. How see-through it is doesn't count.</param>
/// <param name="Strength">How much of it, 0 (none) to 1.</param>
/// <param name="Blend">How it mixes with the model. None lays it flat over it, and so do dissolve, hard mix and division. Hue is the same as color.</param>
public readonly record struct ScenePaint(Color Colour, float Strength, BlendMode? Blend = null);
