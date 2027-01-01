namespace MercuryLibrary.SceneComponents;

/// <summary>One bone of a <see cref="ModelFile"/> or a <see cref="MotionFile"/>.</summary>
/// <param name="Name">What it's called. Motions find a model's bones by it, see <see cref="PlainName"/>.</param>
/// <param name="Parent">The number of the bone it hangs on, always lower than its own, or -1 for none.</param>
/// <param name="Rest">Where it is, counted from its parent, while nothing moves it.</param>
public sealed record ModelBone(string Name, int Parent, BonePlace Rest)
{
    /// <summary>The name without what some programs put in front of it: "mixamorig:Hips" and "Hips" are the same bone.</summary>
    public string PlainName { get; } = Name[(Name.LastIndexOf(':') + 1)..];
}
