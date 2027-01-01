using System.Numerics;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// One motion, as it's kept in a .motion file: standing, a walk, a blow. It has <see cref="Rate"/> pictures a second, each
/// with the place of every bone counted from the bone it hangs on.
///
/// It keeps the bones of the skeleton it was made on, at rest. That's how <see cref="Fit"/> can put it on any other with
/// bones of the same names, also when their lengths or the way they're turned at rest differ.
/// </summary>
public sealed class MotionFile
{
    #region Constants

    // what Write writes. A file with a higher one is refused
    public const int Version = 1;

    public const float Rate = 30;

    public const string Extension = ".motion";

    // how different two skeletons may be and still count as the same, in tiles and in turns
    private const float Same = 0.0005f;

    #endregion

    #region Constructors

    public MotionFile(string name, bool isLoop, float length, IReadOnlyList<ModelBone> bones, BonePlace[][] frames)
    {
        SceneFile.CheckBones(bones);
        if (frames.Length == 0) throw new InvalidDataException("A motion needs at least one picture.");
        if (frames.Any(x => x.Length != bones.Count)) throw new InvalidDataException("Every picture needs a place for every bone.");

        Name = name;
        IsLoop = isLoop;
        Length = length;
        Bones = bones;
        Frames = frames;
    }

    #endregion

    #region Properties

    public string Name { get; }

    // whether it goes round and round. The last picture of one that does is the one before the first
    public bool IsLoop { get; }

    // how many tiles one round of a walk or a run gets the character without its feet sliding, 0 for what stays in place
    public float Length { get; }

    public IReadOnlyList<ModelBone> Bones { get; }

    // by picture, then by bone in the order of Bones
    public BonePlace[][] Frames { get; }

    // from its first picture to its last, or a whole round
    public float Seconds => (IsLoop ? Frames.Length : Frames.Length - 1) / Rate;

    #endregion

    #region Methods

    public static MotionFile Load(string path)
    {
        using var file = File.OpenRead(path);
        return Read(file);
    }

    public static MotionFile Read(Stream stream)
    {
        using var file = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
        SceneFile.ReadStart(file, "MOTN"u8, Version);
        var (name, isLoop, length) = (file.ReadString(), file.ReadBoolean(), file.ReadSingle());
        var bones = SceneFile.ReadBones(file);
        var frames = new BonePlace[SceneFile.ReadCount(file)][];
        for (var i = 0; i < frames.Length; i++) frames[i] = SceneFile.ReadList<BonePlace>(file, bones.Length);
        return new MotionFile(name, isLoop, length, bones, frames);
    }

    public void Save(string path) => SceneFile.Save(path, Write);

    public void Write(Stream stream)
    {
        using var file = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
        SceneFile.WriteStart(file, "MOTN"u8, Version);
        file.Write(Name);
        file.Write(IsLoop);
        file.Write(Length);
        SceneFile.WriteBones(file, Bones);
        file.Write(Frames.Length);
        foreach (var frame in Frames) file.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes<BonePlace>(frame));
    }

    /// <summary>A bone at a moment, 0 to 1 through the motion. One that loops goes on past that.</summary>
    public BonePlace At(float through, int bone)
    {
        var (first, next, part) = Moment(through);
        return BonePlace.Between(Frames[first][bone], Frames[next][bone], part);
    }

    // the two pictures a moment lies between, and how far it is from the first to the second
    internal (int First, int Next, float Part) Moment(float through)
    {
        var last = IsLoop ? Frames.Length : Frames.Length - 1;
        var at = IsLoop ? (through - MathF.Floor(through)) * last : Math.Clamp(through, 0, 1) * last;
        var first = Math.Min((int) at, Frames.Length - 1);
        return (first, IsLoop ? (first + 1) % Frames.Length : Math.Min(first + 1, Frames.Length - 1), at - first);
    }

    /// <summary>
    /// The same motion on another skeleton, with its bones and in its order: every bone turns away from its own rest as the
    /// motion's bone of that name does. Both have to stand the same way at rest (arms out or arms down), or the difference
    /// stays in the motion. Bones the motion doesn't know keep their rest and go along with the one they hang on.
    /// </summary>
    public MotionFile Fit(IReadOnlyList<ModelBone> bones)
    {
        var source = bones.Select(x => Find(Bones, x.Name)).ToArray();
        if (source.SequenceEqual(Enumerable.Range(0, Bones.Count)) && bones.Zip(Bones).All(x => IsSame(x.First, x.Second))) return this;

        var (mine, theirs) = (TurnsOf(Bones, i => Bones[i].Rest.Turn), TurnsOf(bones, i => bones[i].Rest.Turn));
        var longer = Longer(bones, source);
        var frames = new BonePlace[Frames.Length][];
        Parallel.For(0, frames.Length, i =>
        {
            var frame = Frames[i];
            var moved = TurnsOf(Bones, k => frame[k].Turn);
            var turned = new Quaternion[bones.Count];
            var places = new BonePlace[bones.Count];
            for (var k = 0; k < places.Length; k++)
            {
                var (rest, parent) = (bones[k].Rest, bones[k].Parent);
                var above = parent < 0 ? Quaternion.Identity : turned[parent];
                if (source[k] is not (>= 0 and var from))
                {
                    places[k] = rest;
                    turned[k] = Quaternion.Concatenate(rest.Turn, above);
                    continue;
                }

                // how the motion turned its bone away from rest, seen from outside, put on this bone's own rest
                turned[k] = Quaternion.Normalize(Quaternion.Concatenate(Quaternion.Concatenate(theirs[k], Quaternion.Conjugate(mine[from])), moved[from]));

                // and how far it moved it, which is mostly the hips going up and down
                var (was, parentWas) = (Bones[from].Rest, Bones[from].Parent);
                var way = frame[from].At - was.At;
                if (parentWas >= 0) way = Vector3.Transform(way, mine[parentWas]);
                if (parent >= 0) way = Vector3.Transform(way, Quaternion.Conjugate(theirs[parent]));
                places[k] = new BonePlace(rest.At + (way * longer), Quaternion.Normalize(Quaternion.Concatenate(turned[k], Quaternion.Conjugate(above))), rest.Size * frame[from].Size / was.Size);
            }

            frames[i] = places;
        });
        return new MotionFile(Name, IsLoop, Length * longer, bones, frames);
    }

    // how much bigger the other skeleton is: how high up its first shared bone is, the hips
    private float Longer(IReadOnlyList<ModelBone> bones, int[] source)
    {
        var first = Array.FindIndex(source, x => x >= 0);
        if (first < 0) return 1;

        var (height, own) = (SceneFile.Chain(bones, i => bones[i].Rest)[first].M43, SceneFile.Chain(Bones, i => Bones[i].Rest)[source[first]].M43);
        return height > Same && own > Same ? height / own : 1;
    }

    // every bone's turn seen from outside
    private static Quaternion[] TurnsOf(IReadOnlyList<ModelBone> bones, Func<int, Quaternion> turn)
    {
        var turns = new Quaternion[bones.Count];
        for (var i = 0; i < turns.Length; i++) turns[i] = bones[i].Parent < 0 ? turn(i) : Quaternion.Concatenate(turn(i), turns[bones[i].Parent]);
        return turns;
    }

    private static bool IsSame(ModelBone a, ModelBone b) =>
        a.Parent == b.Parent && Vector3.Distance(a.Rest.At, b.Rest.At) < Same && Vector3.Distance(a.Rest.Size, b.Rest.Size) < Same &&
        MathF.Abs(Quaternion.Dot(a.Rest.Turn, b.Rest.Turn)) > 1 - (Same * Same);

    internal static int Find(IReadOnlyList<ModelBone> bones, string name)
    {
        var plain = name[(name.LastIndexOf(':') + 1)..];
        for (var i = 0; i < bones.Count; i++)
        {
            if (string.Equals(bones[i].PlainName, plain, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return -1;
    }

    #endregion
}
