using System.Numerics;
using System.Runtime.CompilerServices;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>A <see cref="ModelFile"/> with its pictures, ready for a <see cref="Scene"/>. Everyone who looks the same shares one.</summary>
public sealed class LoadedModel
{
    private readonly Matrix4x4[] _unbind;
    private readonly ConditionalWeakTable<MotionFile, MotionFile> _fitted = new();

    /// <param name="file">The model.</param>
    /// <param name="pictures">Its parts' pictures, by the names the parts call them. One that's missing leaves the part plain.</param>
    public LoadedModel(ModelFile file, IReadOnlyDictionary<string, TerrainImage> pictures) : this(file, pictures.ToDictionary(x => x.Key, x => new ModelPicture(x.Value)))
    {
    }

    /// <param name="file">The model.</param>
    /// <param name="pictures">Its parts' pictures, by the names the parts call them. One that's missing leaves the part plain.</param>
    public LoadedModel(ModelFile file, IReadOnlyDictionary<string, ModelPicture> pictures)
    {
        File = file;
        Pictures = pictures;
        _unbind = [.. SceneFile.Chain(file.Bones, i => file.Bones[i].Rest).Select(x => Matrix4x4.Invert(x, out var back) ? back : throw new InvalidDataException("A bone is squashed flat at rest."))];
        Middle = (file.Low + file.High) / 2;
        Reach = Vector3.Distance(file.Low, file.High) / 2;
    }

    public ModelFile File { get; }

    public IReadOnlyDictionary<string, ModelPicture> Pictures { get; }

    // the ball it fits in at rest
    internal Vector3 Middle { get; }

    internal float Reach { get; }

    internal IReadOnlyList<Matrix4x4> Unbind => _unbind;

    /// <summary>Reads a .model file without holding up whoever asks. Its pictures are read when it first comes near the view.</summary>
    public static async Task<LoadedModel> LoadAsync(string path)
    {
        var file = await Task.Run(() => ModelFile.Load(path)).ConfigureAwait(false);
        var names = file.Parts.SelectMany(x => new[] { x.Colours, x.Bumps }).Where(x => x.Length > 0).Distinct().ToArray();
        return new LoadedModel(file, names.ToDictionary(x => x, x => new ModelPicture(file.PathOf(x)!)));
    }

    // a motion on this skeleton, worked out once
    internal MotionFile Fitted(MotionFile motion) => _fitted.GetValue(motion, x => x.Fit(File.Bones));
}
