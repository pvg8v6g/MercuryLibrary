using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using MercuryLibrary.SceneComponents;

namespace DemoApp.Checks;

/// <summary>Brings the 3D test program's own files (.bin, .motions, .prop) over to .model and .motion.</summary>
internal static class OldModels
{
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct BodyPoint(Vector3 At, Vector3 Normal, Vector4 Tangent, Vector2 Spot, Vector4 Weights, uint A, uint B, uint C, uint D);

    /// <summary>Everything in the folder, into Models\name and Motions below the other one.</summary>
    public static void Convert(string from, string to)
    {
        var motions = Directory.CreateDirectory(Path.Combine(to, "Motions")).FullName;
        foreach (var path in Directory.GetFiles(from, "*.bin"))
        {
            var model = ReadBody(path);
            SaveModel(model, path, to);
            foreach (var motion in ReadMotions(Path.ChangeExtension(path, ".motions"), model)) motion.Save(Path.Combine(motions, $"{Path.GetFileNameWithoutExtension(path)}_{motion.Name}.motion"));
        }

        foreach (var path in Directory.GetFiles(from, "*.prop")) SaveModel(ReadProp(path), path, to);
    }

    private static void SaveModel(ModelFile model, string path, string to)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var folder = Directory.CreateDirectory(Path.Combine(to, "Models", name)).FullName;
        model.Save(Path.Combine(folder, name + ModelFile.Extension));
        foreach (var picture in new[] { $"{name}.png", $"{name}_normal.png" }) File.Copy(Path.Combine(Path.GetDirectoryName(path)!, picture), Path.Combine(folder, picture), true);
    }

    private static ModelPart[] PartOf(string path, int corners)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return [new ModelPart(name, 0, corners) { Colours = $"{name}.png", Bumps = $"{name}_normal.png" }];
    }

    public static ModelFile ReadProp(string path)
    {
        using var file = new BinaryReader(File.OpenRead(path));
        var (points, corners) = (file.ReadInt32(), file.ReadInt32());
        var read = new ModelPoint[points];
        for (var i = 0; i < points; i++)
        {
            var n = MemoryMarshal.Cast<byte, float>(file.ReadBytes(48));
            read[i] = new ModelPoint(new Vector3(n[..3]), new Vector3(n[3..6]), new Vector4(n[6..10]), new Vector2(n[10..12]));
        }

        return new ModelFile(read, MemoryMarshal.Cast<byte, uint>(file.ReadBytes(corners * 4)).ToArray(), PartOf(path, corners));
    }

    public static ModelFile ReadBody(string path)
    {
        using var file = new BinaryReader(File.OpenRead(path));
        var (points, corners, count) = (file.ReadInt32(), file.ReadInt32(), file.ReadInt32());
        file.ReadInt64();
        var read = MemoryMarshal.Cast<byte, BodyPoint>(file.ReadBytes(points * 80)).ToArray()
            .Select(p => new ModelPoint(p.At, p.Normal, p.Tangent, p.Spot, p.Weights, new PointBones((byte) p.A, (byte) p.B, (byte) p.C, (byte) p.D))).ToArray();
        var triangles = MemoryMarshal.Cast<byte, uint>(file.ReadBytes(corners * 4)).ToArray();
        var rests = new Matrix4x4[count];
        for (var i = 0; i < count; i++) Matrix4x4.Invert(MemoryMarshal.Read<Matrix4x4>(file.ReadBytes(64)), out rests[i]);
        var names = new string[count];
        for (var i = 0; i < count; i++) names[i] = Encoding.UTF8.GetString(file.ReadBytes(64)).TrimEnd('\0');
        var bones = new ModelBone[count];
        for (var i = 0; i < count; i++)
        {
            var parent = Array.IndexOf(names, ParentOf(names[i], names));
            bones[i] = new ModelBone(names[i], parent, BonePlace.FromMatrix(parent < 0 ? rests[i] : rests[i] * Inverse(rests[parent])));
        }

        return new ModelFile(read, triangles, PartOf(path, corners), bones) { Folder = Path.GetDirectoryName(path) };
    }

    // the old motions have every bone counted from the model's middle
    public static IEnumerable<MotionFile> ReadMotions(string path, ModelFile model)
    {
        using var file = new BinaryReader(File.OpenRead(path));
        var (count, bones) = (file.ReadInt32(), file.ReadInt32());
        for (var k = 0; k < count; k++)
        {
            var name = Encoding.UTF8.GetString(file.ReadBytes(16)).TrimEnd('\0');
            var (frames, loops, length) = (new BonePlace[file.ReadInt32()][], file.ReadInt32() != 0, file.ReadSingle());
            for (var i = 0; i < frames.Length; i++)
            {
                var whole = MemoryMarshal.Cast<byte, BonePlace>(file.ReadBytes(bones * 40)).ToArray();
                var chained = whole.Select(x => x.ToMatrix()).ToArray();
                frames[i] = [.. whole.Select((x, b) => model.Bones[b].Parent is >= 0 and var parent ? BonePlace.FromMatrix(chained[b] * Inverse(chained[parent])) : x)];
            }

            yield return new MotionFile(name, loops, MathF.Max(length, 0), model.Bones, frames);
        }
    }

    public static Matrix4x4 Inverse(Matrix4x4 matrix) => Matrix4x4.Invert(matrix, out var inverse) ? inverse : throw new InvalidDataException("A bone is squashed flat.");

    // the old files don't say what hangs on what, but these skeletons all have the same names. Anything else is put on
    // the head, which is wrong for the tips of some shoes: only these files' own motions fit them, an imported model has its real ones
    private static string ParentOf(string name, string[] names)
    {
        var at = name.IndexOf(':') + 1;
        var (front, plain) = (name[..at], name[at..]);
        var side = plain.StartsWith("Left") ? "Left" : plain.StartsWith("Right") ? "Right" : string.Empty;
        var part = plain[side.Length..];
        if (part.StartsWith("Hand") && part.Length > 4) return front + side + (part[^1] == '1' ? "Hand" : part[..^1] + (char) (part[^1] - 1));

        var parent = part switch
        {
            "Hips" => null,
            "Spine" or "UpLeg" => "Hips",
            "Spine1" => "Spine",
            "Spine2" => "Spine1",
            "Neck" or "Shoulder" => "Spine2",
            "Head" => "Neck",
            "Arm" => side + "Shoulder",
            "ForeArm" => side + "Arm",
            "Hand" => side + "ForeArm",
            "Leg" => side + "UpLeg",
            "Foot" => side + "Leg",
            "ToeBase" => side + "Foot",
            "Toe_End" => side + "ToeBase",
            _ => "Head"
        };
        return parent is null ? string.Empty : names.First(x => x[(x.IndexOf(':') + 1)..] == parent);
    }
}
