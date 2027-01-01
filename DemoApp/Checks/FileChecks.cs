using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.SceneComponents;

namespace DemoApp.Checks;

/// <summary>Whether .model and .motion files come back as they were written, and motions fit other skeletons.</summary>
internal static class FileChecks
{
    // from: the 3D test program's Assets
    public static IEnumerable<string> Run(string from)
    {
        var bodies = Directory.GetFiles(from, "*.bin").ToDictionary(x => Path.GetFileNameWithoutExtension(x), x => (Path: x, Model: OldModels.ReadBody(x)));
        foreach (var (name, (path, model)) in bodies)
        {
            var again = Again(model, (x, s) => x.Write(s), s => ModelFile.Read(s));
            var same = Bytes(model.Points).SequenceEqual(Bytes(again.Points)) && model.Corners.SequenceEqual(again.Corners) && model.Bones.SequenceEqual(again.Bones) && model.Parts.SequenceEqual(again.Parts);
            float off = 0, offFit = 0;
            using var old = new BinaryReader(File.OpenRead(Path.ChangeExtension(path, ".motions")));
            old.ReadInt64();
            foreach (var motion in OldModels.ReadMotions(Path.ChangeExtension(path, ".motions"), model))
            {
                var back = Again(motion, (x, s) => x.Write(s), MotionFile.Read);
                same &= back.Name == motion.Name && back.IsLoop == motion.IsLoop && back.Length.Equals(motion.Length) && back.Frames.Zip(motion.Frames).All(x => Bytes(x.First).SequenceEqual(Bytes(x.Second)));
                same &= ReferenceEquals(back.Fit(model.Bones), back);

                // the old file has every bone counted from the middle: chained up again, they have to be there
                old.ReadBytes(28);
                foreach (var frame in motion.Frames)
                {
                    var whole = MemoryMarshal.Cast<byte, BonePlace>(old.ReadBytes(model.Bones.Count * 40)).ToArray();
                    var chained = Chain(model.Bones, frame);
                    off = Math.Max(off, whole.Zip(chained).Max(x => Most(x.First.ToMatrix() - x.Second)));
                }

                // the same skeleton with every bone turned some other way at rest: the body has to move just the same
                var (turned, twists) = Twist(model.Bones);
                var fitted = motion.Fit(turned);
                for (var i = 0; i < motion.Frames.Length; i += 5)
                {
                    var (mine, theirs) = (Chain(model.Bones, motion.Frames[i]), Chain(turned, fitted.Frames[i]));
                    for (var b = 0; b < mine.Length; b++) offFit = Math.Max(offFit, Most(mine[b] - (Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(twists[b])) * theirs[b])));
                }
            }

            yield return $"{name}: {model.Points.Length} points, {model.Corners.Length / 3} triangles, {model.Bones.Count} bones, {model.High.Z:0.00} tall. Comes back the same: {same}. Furthest off: chained {off:0.000000}, on turned bones {offFit:0.000000}";
        }

        // one motion on everybody: how far their own feet and hands are from where their own motion has them
        foreach (var (name, (path, model)) in bodies)
        {
            var walk = OldModels.ReadMotions(Path.ChangeExtension(bodies["tavren"].Path, ".motions"), bodies["tavren"].Model).First(x => x.Name == "walk").Fit(model.Bones);
            var own = OldModels.ReadMotions(Path.ChangeExtension(path, ".motions"), model).First(x => x.Name == "walk");
            var (a, b) = (Chain(model.Bones, walk.Frames[0]), Chain(model.Bones, own.Frames[0]));
            float Off(string bone) => Vector3.Distance(a[model.FindBone(bone)].Translation, b[model.FindBone(bone)].Translation);
            yield return $"Tavren's walk on {name}: length {walk.Length:0.00} (own {own.Length:0.00}), foot {Off("LeftFoot"):0.000}, hand {Off("LeftHand"):0.000}, head {Off("Head"):0.000} tiles from their own";
        }

        foreach (var (what, bad) in new (string, Action)[]
                 {
                     ("another file", () => ModelFile.Read(new MemoryStream(new byte[100]))),
                     ("a file cut short", () => { var s = new MemoryStream(); bodies["tavren"].Model.Write(s); ModelFile.Read(new MemoryStream(s.ToArray()[..90000])); }),
                     ("a corner too many", () => _ = new ModelFile([], [0, 0, 0], [])),
                     ("a bone before its parent", () => _ = new ModelFile([], [], [], [new ModelBone("a", 0, BonePlace.None)]))
                 })
        {
            string answer;
            try
            {
                bad();
                answer = "NOT refused";
            }
            catch (InvalidDataException e)
            {
                answer = $"refused: {e.Message}";
            }

            yield return $"{what} is {answer}";
        }
    }

    private static T Again<T>(T thing, Action<T, Stream> write, Func<Stream, T> read)
    {
        using var stream = new MemoryStream();
        write(thing, stream);
        stream.Position = 0;
        return read(stream);
    }

    private static ReadOnlySpan<byte> Bytes<T>(T[] list) where T : unmanaged => MemoryMarshal.AsBytes<T>(list);

    private static Matrix4x4[] Chain(IReadOnlyList<ModelBone> bones, BonePlace[] frame)
    {
        var chained = new Matrix4x4[frame.Length];
        for (var i = 0; i < frame.Length; i++) chained[i] = bones[i].Parent < 0 ? frame[i].ToMatrix() : frame[i].ToMatrix() * chained[bones[i].Parent];
        return chained;
    }

    private static (ModelBone[] Bones, Quaternion[] Twists) Twist(IReadOnlyList<ModelBone> bones)
    {
        var random = new Random(1);
        var twists = bones.Select(_ => Quaternion.CreateFromYawPitchRoll(random.NextSingle() * 6, random.NextSingle() * 6, random.NextSingle() * 6)).ToArray();
        var rests = Chain(bones, [.. bones.Select(x => x.Rest)]);
        var turned = rests.Select((x, i) => Matrix4x4.CreateFromQuaternion(twists[i]) * x).ToArray();
        return ([.. bones.Select((x, i) => x with { Rest = BonePlace.FromMatrix(x.Parent < 0 ? turned[i] : turned[i] * OldModels.Inverse(turned[x.Parent])) })], twists);
    }

    private static float Most(Matrix4x4 m)
    {
        float most = 0;
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 4; column++) most = Math.Max(most, MathF.Abs(m[row, column]));
        return most;
    }
}
