using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// A picture on a <see cref="LoadedModel"/>. One from a file is only read while it's put on the graphics card, which keeps
/// it from then on, so a world full of models doesn't hold all their pixels a second time.
/// </summary>
public sealed class ModelPicture
{
    private readonly TerrainImage? _given;
    private TerrainImage? _held;

    public ModelPicture(string path) => Path = path;

    public ModelPicture(TerrainImage picture) => _given = picture;

    /// <summary>The file it's in, null when it was made in memory.</summary>
    public string? Path { get; }

    /// <summary>Its pixels, null when the file can't be read.</summary>
    public async Task<TerrainImage?> ReadAsync() => _given ?? _held ?? await TerrainImage.LoadAsync(Path!).ConfigureAwait(false);

    // for looking at its pixels over and over, which keeps them
    internal TerrainImage? Hold() => _given ?? (_held ??= Task.Run(ReadAsync).GetAwaiter().GetResult());
}
