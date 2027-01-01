using System.Numerics;
using MercuryLibrary.TerrainComponents;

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

    /// <summary>
    /// A stretch or a lean, after the size and before the turn, so along the axes it has in its file: a bridge made longer without
    /// getting wider, or one that goes up to a higher bank while its posts stay upright. None by default. It holds no move.
    /// </summary>
    public Matrix4x4 Shape { get; set; } = Matrix4x4.Identity;

    /// <summary>The motions it's in, each laid over the ones before. None leaves it at rest. Set a new list rather than change this one.</summary>
    public IReadOnlyList<MotionLayer> Motions { get; set; } = [];

    /// <summary>What its colours are multiplied with.</summary>
    public Vector3 Tint { get; set; } = Vector3.One;

    /// <summary>A colour laid over it after the light, as a <see cref="PictureBox"/>'s tint is: a white flash, or somebody turned to stone.</summary>
    public ScenePaint Paint { get; set; }

    /// <summary>How much of it there is, 0 to 1. Less than 1 shows what's behind it, without a shadow or lines, as a prop that isn't placed yet.</summary>
    public float Opacity { get; set; } = 1;

    public bool IsShown { get; set; } = true;

    public bool HasShadow { get; set; } = true;

    /// <summary>
    /// How dark the soft round shadow on the ground right under it is, 0 (none) to 1, so that nobody seems to float when the sun
    /// is high or there's none. It stays on the ground when somebody jumps.
    /// </summary>
    public float Contact { get; set; }

    /// <summary>How many tiles across that one is.</summary>
    public float ContactWidth { get; set; } = 0.9f;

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

    /// <summary>
    /// How many tiles along a line it meets the model's triangles, as it stands now. The holes in its pictures aren't met, so
    /// a line goes between the leaves of a tree. Null when it never does.
    /// </summary>
    /// <param name="from">Where the line starts.</param>
    /// <param name="way">Which way it goes, as <see cref="SceneCamera.FromPicture"/> gives it.</param>
    public float? Hit(Vector3 from, Vector3 way)
    {
        if (way == Vector3.Zero || Size <= 0) return null;

        way = Vector3.Normalize(way);
        var middle = Vector3.Transform(Model.Middle, InWorld);
        var reach = Reach;
        if (Vector3.Cross(middle - from, way).Length() > reach || Vector3.Dot(middle - from, way) < -reach) return null;

        // the line as the model has it at rest, which a pose that moves its points does without
        var file = Model.File;
        var points = Motions.Count > 0 && file.Bones.Count > 0 ? PosedPoints() : null;
        if (points is null)
        {
            Matrix4x4.Invert(InWorld, out var back);
            (from, way) = (Vector3.Transform(from, back), Vector3.TransformNormal(way, back));
        }

        float? nearest = null;
        foreach (var part in file.Parts)
        {
            if (HiddenParts.Contains(part.Name)) continue;

            var holes = part.HasHoles ? Model.Pictures.GetValueOrDefault(part.Colours)?.Hold() : null;
            for (var i = part.FirstCorner; i < part.FirstCorner + part.CornerCount; i += 3)
            {
                var (a, b, c) = (file.Corners[i], file.Corners[i + 1], file.Corners[i + 2]);
                var start = At(a);
                var (toB, toC) = (At(b) - start, At(c) - start);
                var across = Vector3.Cross(way, toC);
                var flat = Vector3.Dot(toB, across);
                if (flat == 0) continue;

                var u = Vector3.Dot(from - start, across) / flat;
                if (u is < 0 or > 1) continue;

                var up = Vector3.Cross(from - start, toB);
                var v = Vector3.Dot(way, up) / flat;
                if (v < 0 || u + v > 1) continue;

                // where it stands and its shape don't change how far along it is, as the way was shrunk with the model
                var along = Vector3.Dot(toC, up) / flat;
                if (along < 0 || along >= nearest) continue;

                if (holes is not null && IsHole(holes, (file.Points[a].Spot * (1 - u - v)) + (file.Points[b].Spot * u) + (file.Points[c].Spot * v))) continue;

                nearest = along;
            }
        }

        return nearest;

        Vector3 At(uint point) => points is null ? file.Points[point].At : points[point];
    }

    private static bool IsHole(TerrainImage picture, Vector2 spot)
    {
        var (x, y) = ((int) ((spot.X - MathF.Floor(spot.X)) * picture.Width), (int) ((spot.Y - MathF.Floor(spot.Y)) * picture.Height));
        return picture.Pixels[(((Math.Min(y, picture.Height - 1) * picture.Width) + Math.Min(x, picture.Width - 1)) * 4) + 3] < 128;
    }

    // its points in the world. It may be asked from any thread, so it leaves the drawing thread's pose alone
    private Vector3[] PosedPoints()
    {
        var (file, layers, world) = (Model.File, Layers(), InWorld);
        var bones = new Matrix4x4[file.Bones.Count];
        for (var i = 0; i < bones.Length; i++) bones[i] = Posed(layers, i).ToMatrix() * (file.Bones[i].Parent < 0 ? world : bones[file.Bones[i].Parent]);
        Matrix4x4[] held = [.. bones.Select((x, i) => Model.Unbind[i] * x)];
        return Array.ConvertAll(file.Points, x => (Vector3.Transform(x.At, held[x.Bones.First]) * x.Weights.X) + (Vector3.Transform(x.At, held[x.Bones.Second]) * x.Weights.Y)
            + (Vector3.Transform(x.At, held[x.Bones.Third]) * x.Weights.Z) + (Vector3.Transform(x.At, held[x.Bones.Fourth]) * x.Weights.W));
    }

    // a motion can reach further than the model does at rest
    internal const float MostReach = 1.6f;

    // how far from its middle it can be, in any motion
    internal float Reach => ReachAtRest * (Motions.Count > 0 ? MostReach : 1);

    internal float ReachAtRest => Model.Reach * Size * Widest;

    // at least as much as its shape stretches anything, and exactly that when it only stretches
    internal float Widest
    {
        get
        {
            if (Shape.IsIdentity) return 1;

            var (x, y, z) = (Vector3.Abs(new Vector3(Shape.M11, Shape.M12, Shape.M13)), Vector3.Abs(new Vector3(Shape.M21, Shape.M22, Shape.M23)), Vector3.Abs(new Vector3(Shape.M31, Shape.M32, Shape.M33)));
            var down = x + y + z;
            return MathF.Sqrt(Math.Max(Vector3.Dot(x, Vector3.One), Math.Max(Vector3.Dot(y, Vector3.One), Vector3.Dot(z, Vector3.One))) * Math.Max(down.X, Math.Max(down.Y, down.Z)));
        }
    }

    internal Matrix4x4 InWorld => Matrix4x4.CreateScale(Size) * Shape * Matrix4x4.CreateFromQuaternion(Turn) * Matrix4x4.CreateTranslation(At);

    // what every point held by a bone goes through, for the shader
    internal ReadOnlySpan<Matrix4x4> Pose()
    {
        var bones = Model.File.Bones;

        // without any all of it moves as one
        if (bones.Count == 0) return new[] { InWorld };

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
