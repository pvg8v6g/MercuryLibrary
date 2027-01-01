using System.Numerics;

namespace MercuryLibrary.SceneComponents;

/// <summary>One motion a <see cref="SceneModel"/> is in.</summary>
/// <param name="Motion">The motion. It may be made on another skeleton with the same bone names.</param>
/// <param name="Through">How far through it is, 0 to 1. One that loops goes on past that.</param>
/// <param name="Amount">How much of it there is over the ones before it, 0 to 1.</param>
public readonly record struct MotionLayer(MotionFile Motion, float Through, float Amount = 1);

/// <summary>A character or a prop standing in a <see cref="Scene"/>.</summary>
public sealed class SceneModel(LoadedModel model)
{
    #region Fields

    // the drawing thread's own, so that nothing is made anew every frame
    private BonePlace[] _places = [];
    private Matrix4x4[] _bones = [];
    private Matrix4x4[] _held = [];

    #endregion

    #region Properties

    public LoadedModel Model { get; set; } = model;

    /// <summary>Where its feet are.</summary>
    public Vector3 At { get; set; }

    /// <summary>How it's turned. It faces south without any, see <see cref="Facing"/>.</summary>
    public Quaternion Turn { get; set; } = Quaternion.Identity;

    public float Size { get; set; } = 1;

    /// <summary>The motions it's in, each laid over the ones before. None leaves it at rest. Set a new list rather than change this one.</summary>
    public IReadOnlyList<MotionLayer> Motions { get; set; } = [];

    /// <summary>What its colours are multiplied with.</summary>
    public Vector3 Tint { get; set; } = Vector3.One;

    public bool IsShown { get; set; } = true;

    public bool HasShadow { get; set; } = true;

    /// <summary>Whether a light line shows where it is while something stands in front of it. For whoever the player follows or fights.</summary>
    public bool IsSeenThrough { get; set; }

    /// <summary>Too thin to hide anyone, as railings are: nobody gets a line for standing behind it.</summary>
    public bool IsThin { get; set; }

    /// <summary>The names of its parts that are left out.</summary>
    public IReadOnlyCollection<string> HiddenParts { get; set; } = [];

    #endregion

    #region Methods

    /// <summary>The turn that makes a model face this way over the ground.</summary>
    public static Quaternion Facing(Vector2 way) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Atan2(way.X, -way.Y));

    /// <summary>Where one of its bones is in the world now, to put something in a hand or over a head. Null when it has none by that name.</summary>
    public Matrix4x4? PlaceOf(string bone)
    {
        var bones = Model.File.Bones;
        var i = Model.File.FindBone(bone);
        if (i < 0) return null;

        var layers = Layers();
        var place = Matrix4x4.Identity;
        for (; i >= 0; i = bones[i].Parent) place *= Posed(layers, i).ToMatrix();
        return place * InWorld;
    }

    internal Matrix4x4 InWorld => Matrix4x4.CreateScale(Size) * Matrix4x4.CreateFromQuaternion(Turn) * Matrix4x4.CreateTranslation(At);

    // what every point held by a bone goes through, for the shader
    internal ReadOnlySpan<Matrix4x4> Pose()
    {
        var bones = Model.File.Bones;
        if (_bones.Length != bones.Count) (_places, _bones, _held) = (new BonePlace[bones.Count], new Matrix4x4[bones.Count], new Matrix4x4[bones.Count]);

        for (var i = 0; i < _places.Length; i++) _places[i] = bones[i].Rest;
        foreach (var (motion, through, amount) in Motions)
        {
            if (amount <= 0) continue;

            var fitted = Model.Fitted(motion);
            var (first, next, part) = fitted.Moment(through);
            var (a, b) = (fitted.Frames[first], fitted.Frames[next]);
            for (var i = 0; i < _places.Length; i++)
            {
                var place = BonePlace.Between(a[i], b[i], part);
                _places[i] = amount >= 1 ? place : BonePlace.Between(_places[i], place, amount);
            }
        }

        var world = InWorld;
        for (var i = 0; i < _bones.Length; i++) _bones[i] = _places[i].ToMatrix() * (bones[i].Parent < 0 ? world : _bones[bones[i].Parent]);
        for (var i = 0; i < _held.Length; i++) _held[i] = Model.Unbind[i] * _bones[i];
        return _held;
    }

    private (MotionFile Motion, MotionLayer Layer)[] Layers() => [.. Motions.Where(x => x.Amount > 0).Select(x => (Model.Fitted(x.Motion), x))];

    private BonePlace Posed((MotionFile Motion, MotionLayer Layer)[] layers, int bone)
    {
        var place = Model.File.Bones[bone].Rest;
        foreach (var (motion, layer) in layers) place = BonePlace.Between(place, motion.At(layer.Through, bone), Math.Min(1, layer.Amount));
        return place;
    }

    #endregion
}
