using System.Numerics;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// A 3D model as it's kept in a .model file: a character with its bones, or a prop without any. Lengths are in tiles, X is
/// east, Y is north, Z is up, and a model faces south (-Y) with its feet at 0. Seen from outside, a triangle's corners go
/// counterclockwise. Its motions are files of their own, see <see cref="MotionFile"/>.
/// </summary>
public sealed class ModelFile
{
    #region Constants

    // what Write writes. A file with a higher one is refused
    public const int Version = 1;

    public const int MostBones = 256;

    public const string Extension = ".model";

    #endregion

    #region Constructors

    /// <summary>Makes sure everything fits together: what doesn't throws an <see cref="InvalidDataException"/> that says what's wrong.</summary>
    public ModelFile(ModelPoint[] points, uint[] corners, IReadOnlyList<ModelPart> parts, IReadOnlyList<ModelBone>? bones = null)
    {
        bones ??= [];
        if (corners.Length % 3 != 0) throw new InvalidDataException("The corners aren't whole triangles.");
        if (corners.Any(x => x >= points.Length)) throw new InvalidDataException("A triangle has a corner at a point that isn't there.");

        foreach (var part in parts)
        {
            if (part.FirstCorner < 0 || part.CornerCount < 0 || part.CornerCount % 3 != 0 || (long) part.FirstCorner + part.CornerCount > corners.Length)
                throw new InvalidDataException($"The part {part.Name} has triangles that aren't there.");
        }

        SceneFile.CheckBones(bones);
        if (bones.Count > 0 && points.Any(x => x.Bones.First >= bones.Count || x.Bones.Second >= bones.Count || x.Bones.Third >= bones.Count || x.Bones.Fourth >= bones.Count))
            throw new InvalidDataException("A point hangs on a bone that isn't there.");

        Points = points;
        Corners = corners;
        Parts = parts;
        Bones = bones;
        if (points.Length > 0)
        {
            Low = points.Aggregate(new Vector3(float.MaxValue), (low, x) => Vector3.Min(low, x.At));
            High = points.Aggregate(new Vector3(float.MinValue), (high, x) => Vector3.Max(high, x.At));
        }
    }

    #endregion

    #region Properties

    public ModelPoint[] Points { get; }

    // three numbers of Points to a triangle
    public uint[] Corners { get; }

    public IReadOnlyList<ModelPart> Parts { get; }

    // none for a prop. Every bone comes after the one it hangs on
    public IReadOnlyList<ModelBone> Bones { get; }

    // the corners of the box it stands in at rest
    public Vector3 Low { get; }

    public Vector3 High { get; }

    // where it was loaded from: its parts' pictures are counted from here. Null for one made in memory
    public string? Folder { get; init; }

    #endregion

    #region Methods

    public static ModelFile Load(string path)
    {
        using var file = File.OpenRead(path);
        return Read(file, Path.GetDirectoryName(Path.GetFullPath(path)));
    }

    public static ModelFile Read(Stream stream, string? folder = null)
    {
        using var file = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
        SceneFile.ReadStart(file, "MODL"u8, Version);
        var points = SceneFile.ReadList<ModelPoint>(file);
        var corners = SceneFile.ReadList<uint>(file);
        var parts = new ModelPart[SceneFile.ReadCount(file)];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = new ModelPart(file.ReadString(), file.ReadInt32(), file.ReadInt32())
            {
                Colours = file.ReadString(),
                Bumps = file.ReadString(),
                Colour = new Vector4(file.ReadSingle(), file.ReadSingle(), file.ReadSingle(), file.ReadSingle()),
                HasHoles = file.ReadBoolean(),
                IsTwoSided = file.ReadBoolean()
            };
        }

        return new ModelFile(points, corners, parts, SceneFile.ReadBones(file)) { Folder = folder };
    }

    public void Save(string path) => SceneFile.Save(path, Write);

    public void Write(Stream stream)
    {
        using var file = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
        SceneFile.WriteStart(file, "MODL"u8, Version);
        SceneFile.WriteList<ModelPoint>(file, Points);
        SceneFile.WriteList<uint>(file, Corners);
        file.Write(Parts.Count);
        foreach (var part in Parts)
        {
            file.Write(part.Name);
            file.Write(part.FirstCorner);
            file.Write(part.CornerCount);
            file.Write(part.Colours);
            file.Write(part.Bumps);
            file.Write(part.Colour.X);
            file.Write(part.Colour.Y);
            file.Write(part.Colour.Z);
            file.Write(part.Colour.W);
            file.Write(part.HasHoles);
            file.Write(part.IsTwoSided);
        }

        SceneFile.WriteBones(file, Bones);
    }

    /// <summary>The full path of one of its pictures, or null when there's none.</summary>
    public string? PathOf(string picture) => picture.Length == 0 ? null : Path.Combine(Folder ?? string.Empty, picture);

    /// <summary>The bone with a name, with or without what some programs put in front of it, or -1.</summary>
    public int FindBone(string name) => MotionFile.Find(Bones, name);

    #endregion
}
