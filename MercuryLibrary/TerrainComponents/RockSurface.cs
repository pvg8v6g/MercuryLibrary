using Windows.UI;

namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// One kind of rock: a texture that repeats without seams, and another that shows in patches over it, if any.
/// </summary>
public sealed record RockTexture(TerrainImage Texture, TerrainImage? Patches = null);

/// <summary>
/// The rock on the land of a <see cref="TerrainView"/>. Its texture is put on by the graphics card, upright on the steep
/// faces, so it's sharp from every side and however near it is. A picture laid on from straight above can't be: a cliff is
/// only a few of its pixels wide.
/// </summary>
/// <param name="Kinds">The kinds of rock there are, up to <see cref="MostKinds"/>.</param>
/// <param name="Cover">Seen from straight above, one copy over all the land: how much of each spot is rock in red (steep faces
/// always are), how dark it is in green (0 not at all), and whether it's
/// under water in blue.</param>
public sealed record RockSurface(IReadOnlyList<RockTexture> Kinds, TerrainImage Cover)
{
    // the most kinds of rock one land shows
    public const int MostKinds = 8;

    // with more than one kind, how much of each stands where, seen from above like the cover: the first picture's red, green,
    // blue and alpha are the first four kinds, a second picture's the next four
    public IReadOnlyList<TerrainImage> Shares { get; init; } = [];

    // lengths are in metres, so it looks the same whatever the map's scale
    public float PixelsPerMetre { get; init; } = 48;

    // how many metres one unit of the land's height is
    public float MetresPerUnit { get; init; } = 5;

    // the metres one repeat of a texture covers
    public float TextureSize { get; init; } = 3;

    public float PatchSize { get; init; } = 1.8f;

    public float PatchAmount { get; init; } = 0.13f;

    // where the land's corner lies in the world, in map pixels, and the number its patches come from: the same rock always
    // stands at the same place in the world
    public float OriginX { get; init; }

    public float OriginY { get; init; }

    public int Seed { get; init; } = 1;

    // what lies under water is seen through this colour, by its alpha
    public Color WaterColor { get; init; }
}

/// <summary>
/// A sharper picture of a part of the ground, where the view is looking, for land too big for one picture. The place and
/// size are in map pixels from the land's north west corner, on the ground's own picture.
/// </summary>
public sealed record GroundDetail(TerrainImage Picture, float X, float Y, float Width, float Height);
