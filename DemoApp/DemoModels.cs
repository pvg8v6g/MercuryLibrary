using System.Numerics;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;

namespace DemoApp;

/// <summary>Simple models made from code, so the demo needs no files for them.</summary>
public static class DemoModels
{
    public static LoadedModel Box(Vector3 size, Vector4 colour) => Made([(Boxed(size, size.Z / 2), colour)]);

    /// <summary>A trunk with a round crown.</summary>
    public static LoadedModel Tree() => Made([(Boxed(new Vector3(0.35f, 0.35f, 1), 0.5f), new Vector4(0.35f, 0.2f, 0.1f, 1)), (Ball(0.95f, 1.7f), new Vector4(0.12f, 0.36f, 0.1f, 1))]);

    /// <summary>Somebody: a body and a head.</summary>
    public static LoadedModel Person(Vector4 colour) => Made([(Boxed(new Vector3(0.5f, 0.35f, 0.8f), 0.4f), colour), (Ball(0.32f, 1.05f), new Vector4(0.85f, 0.6f, 0.45f, 1))]);

    private static LoadedModel Made(IEnumerable<(IEnumerable<(Vector3 At, Vector3 Normal)[]> Sides, Vector4 Colour)> shapes)
    {
        List<ModelPoint> points = [];
        List<uint> corners = [];
        List<ModelPart> parts = [];
        foreach (var (sides, colour) in shapes)
        {
            var from = corners.Count;
            foreach (var side in sides)
            {
                var first = (uint) points.Count;
                points.AddRange(side.Select(x => new ModelPoint(x.At, x.Normal, new Vector4(MathF.Abs(x.Normal.Z) > 0.9f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, x.Normal)), 1), default)));
                corners.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            }

            parts.Add(new ModelPart($"Part {parts.Count}", from, corners.Count - from) { Colour = colour });
        }

        return new LoadedModel(new ModelFile([.. points], [.. corners], [.. parts]), new Dictionary<string, TerrainImage>());
    }

    private static IEnumerable<(Vector3, Vector3)[]> Boxed(Vector3 size, float middle)
    {
        foreach (var (normal, right) in new[] { (Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitX, -Vector3.UnitY), (Vector3.UnitY, -Vector3.UnitX), (-Vector3.UnitY, Vector3.UnitX), (Vector3.UnitZ, Vector3.UnitX), (-Vector3.UnitZ, -Vector3.UnitX) })
        {
            var up = Vector3.Cross(normal, right);
            yield return [.. new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }.Select(x => (((normal + (right * x.Item1) + (up * x.Item2)) * size / 2) + new Vector3(0, 0, middle), normal))];
        }
    }

    private static IEnumerable<(Vector3, Vector3)[]> Ball(float radius, float middle)
    {
        const int around = 20, down = 10;
        for (var i = 0; i < around; i++)
        for (var j = 0; j < down; j++)
            yield return [At(i, j + 1), At(i + 1, j + 1), At(i + 1, j), At(i, j)];

        (Vector3, Vector3) At(int i, int j)
        {
            var (sin, cos) = MathF.SinCos(j * MathF.PI / down);
            var way = new Vector3(sin * MathF.Cos(i * MathF.Tau / around), sin * MathF.Sin(i * MathF.Tau / around), cos);
            return ((way * radius) + new Vector3(0, 0, middle), way);
        }
    }
}
