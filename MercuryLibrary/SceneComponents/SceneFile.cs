using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace MercuryLibrary.SceneComponents;

/// <summary>What .model and .motion files have in common: four letters, a version number, and how things are kept.</summary>
internal static class SceneFile
{
    // no list in a file is longer than this. A broken number would otherwise ask for all the memory there is
    private const int Most = 50_000_000;

    public static void WriteStart(BinaryWriter file, ReadOnlySpan<byte> letters, int version)
    {
        file.Write(letters);
        file.Write(version);
    }

    /// <summary>The file's version, after making sure it's the right kind and not newer than this library.</summary>
    public static int ReadStart(BinaryReader file, ReadOnlySpan<byte> letters, int newest)
    {
        if (!file.ReadBytes(4).AsSpan().SequenceEqual(letters)) throw new InvalidDataException($"This isn't a {Encoding.ASCII.GetString(letters)} file.");

        var version = file.ReadInt32();
        return version >= 1 && version <= newest ? version : throw new InvalidDataException($"The file's version {version} is newer than this library knows ({newest}).");
    }

    public static int ReadCount(BinaryReader file)
    {
        var count = file.ReadInt32();
        return count is >= 0 and <= Most ? count : throw new InvalidDataException("The file is damaged: a count makes no sense.");
    }

    public static void WriteList<T>(BinaryWriter file, ReadOnlySpan<T> list) where T : unmanaged
    {
        file.Write(list.Length);
        file.Write(MemoryMarshal.AsBytes(list));
    }

    public static T[] ReadList<T>(BinaryReader file) where T : unmanaged => ReadList<T>(file, ReadCount(file));

    public static T[] ReadList<T>(BinaryReader file, int count) where T : unmanaged
    {
        var room = file.BaseStream;
        if (room.CanSeek && (long) count * Marshal.SizeOf<T>() > room.Length - room.Position) throw new InvalidDataException("The file is damaged: it ends too soon.");

        var list = new T[count];
        room.ReadExactly(MemoryMarshal.AsBytes(list.AsSpan()));
        return list;
    }

    public static void WriteBones(BinaryWriter file, IReadOnlyList<ModelBone> bones)
    {
        file.Write(bones.Count);
        foreach (var bone in bones)
        {
            file.Write(bone.Name);
            file.Write(bone.Parent);
            file.Write(MemoryMarshal.AsBytes(new ReadOnlySpan<BonePlace>([bone.Rest])));
        }
    }

    public static ModelBone[] ReadBones(BinaryReader file)
    {
        var bones = new ModelBone[ReadCount(file)];
        for (var i = 0; i < bones.Length; i++) bones[i] = new ModelBone(file.ReadString(), file.ReadInt32(), ReadList<BonePlace>(file, 1)[0]);
        return bones;
    }

    public static void CheckBones(IReadOnlyList<ModelBone> bones)
    {
        if (bones.Count > ModelFile.MostBones) throw new InvalidDataException($"There are {bones.Count} bones, and {ModelFile.MostBones} is the most.");

        for (var i = 0; i < bones.Count; i++)
        {
            if (bones[i].Parent < -1 || bones[i].Parent >= i) throw new InvalidDataException($"The bone {bones[i].Name} has to come after the one it hangs on.");
        }
    }

    /// <summary>Where every bone is counted from the model's own middle, from where each is counted from its parent.</summary>
    public static Matrix4x4[] Chain(IReadOnlyList<ModelBone> bones, Func<int, BonePlace> place)
    {
        var chained = new Matrix4x4[bones.Count];
        for (var i = 0; i < chained.Length; i++)
        {
            var own = place(i).ToMatrix();
            chained[i] = bones[i].Parent < 0 ? own : own * chained[bones[i].Parent];
        }

        return chained;
    }

    /// <summary>Written in full beside it first, so that a file is never left half written.</summary>
    public static void Save(string path, Action<Stream> write)
    {
        var fresh = path + ".new";
        using (var file = File.Create(fresh)) write(file);
        File.Move(fresh, path, true);
    }
}
