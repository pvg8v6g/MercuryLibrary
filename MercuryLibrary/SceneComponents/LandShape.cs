using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// A land's triangles on the graphics card, in blocks, so only those in view are drawn. Level blocks are two triangles.
/// It can be made on any thread.
/// </summary>
internal sealed class LandShape : IDisposable
{
    // how many samples a block goes on for each way
    private const int BlockSize = 36;

    // its triangles, and what it fits in, in map pixels from the land's corner with y up
    private readonly record struct Block(uint First, uint Count, Vector3 Low, Vector3 High);

    private readonly Block[] _blocks, _stones;
    private IntPtr _points, _corners;

    public LandShape(IntPtr device, LandAround land)
    {
        var heights = Heights = land.Heights;
        var (across, down) = ((heights.Columns + BlockSize - 2) / BlockSize, (heights.Rows + BlockSize - 2) / BlockSize);
        var made = new (List<uint> Corners, float Low, float High)[across * down];
        Parallel.For(0, made.Length, i => made[i] = Make(land, i % across * BlockSize, i / across * BlockSize));

        _blocks = new Block[made.Length];
        var (stonePoints, stones) = LandRim.Make(land);
        var ground = made.Sum(x => x.Corners.Count);
        var corners = new uint[ground + stones.Sum(x => x.Length)];
        var first = 0;
        for (var i = 0; i < made.Length; i++)
        {
            var (own, low, high) = made[i];
            own.CopyTo(corners, first);
            var (left, top) = (i % across * BlockSize, i / across * BlockSize);
            var (right, bottom) = (Math.Min(left + BlockSize, heights.Columns - 1), Math.Min(top + BlockSize, heights.Rows - 1));
            _blocks[i] = new Block((uint) first, (uint) own.Count, new Vector3(left * heights.ColumnSpacing, low * heights.UnitHeight, top * heights.RowSpacing),
                new Vector3(right * heights.ColumnSpacing, high * heights.UnitHeight, bottom * heights.RowSpacing));
            first += own.Count;
        }

        _stones = [];
        if (ground == 0) return;

        // the stones come after the ground, each a block of its own
        var points = TerrainParts.Corners(heights);
        if (land.HasNeighbours) LeanBorders(points, land);
        var room = points.Length;
        _stones = new Block[stones.Count];
        for (var i = 0; i < stones.Count; i++)
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            for (var k = 0; k < stones[i].Length; k++)
            {
                var at = stonePoints[(int) stones[i][k]].Position;
                (low, high) = (Vector3.Min(low, at), Vector3.Max(high, at));
                corners[first + k] = stones[i][k] + (uint) room;
            }

            _stones[i] = new Block((uint) first, (uint) stones[i].Length, low, high);
            first += stones[i].Length;
        }

        if (stonePoints.Count > 0) points = [.. points, .. stonePoints];
        _points = D3D11.CreateBuffer<TerrainParts.Vertex>(device, points, D3D11.BindVertices, D3D11.UsageImmutable);
        _corners = D3D11.CreateBuffer<uint>(device, corners, D3D11.BindIndices, D3D11.UsageImmutable);
    }

    public TerrainHeights Heights { get; }

    // which way the ground faces along the land's border, from what lies on both sides of it
    private static void LeanBorders(TerrainParts.Vertex[] points, LandAround land)
    {
        var heights = land.Heights;
        var (across, down) = (heights.ColumnSpacing, heights.RowSpacing);

        // a land of only a few points would take the slope of what's far away for its own
        if (MathF.Max(across, down) > land.Tile) return;

        for (var row = 0; row < heights.Rows; row++)
        for (var column = 0; column < heights.Columns; column += row == 0 || row == heights.Rows - 1 ? 1 : heights.Columns - 1)
        {
            var (x, z) = (column * across, row * down);
            var here = land.GroundAt(x, z);
            if (float.IsNaN(here)) continue;

            var i = (row * heights.Columns) + column;
            var (west, east) = Sides(At(x - across, z), At(x + across, z));
            var (north, south) = Sides(At(x, z - down), At(x, z + down));
            points[i] = points[i] with { Normal = Vector3.Normalize(new Vector3((west - east) / (2 * across), 1, (north - south) / (2 * down))) };

            // where the world ends the slope goes on
            (float, float) Sides(float before, float after) => (float.IsNaN(before) ? float.IsNaN(after) ? here : (2 * here) - after : before, float.IsNaN(after) ? float.IsNaN(before) ? here : (2 * here) - before : after);
        }

        float At(float x, float z) => land.GroundAt(x, z);
    }

    /// <summary>Draws the blocks that are in view, neighbours in one go.</summary>
    public void Draw(IntPtr context, bool hasStones, Func<Vector3, Vector3, bool> sees)
    {
        if (_corners == IntPtr.Zero) return;

        D3D11.SetTriangles(context, _points, (uint) Marshal.SizeOf<TerrainParts.Vertex>(), _corners);
        var (first, count) = (0u, 0u);
        foreach (var block in hasStones ? _blocks.Concat(_stones) : _blocks)
        {
            if (block.Count == 0 || !sees(block.Low, block.High)) continue;

            if (first + count != block.First)
            {
                if (count > 0) D3D11.DrawIndexed(context, count, first);
                (first, count) = (block.First, 0);
            }

            count += block.Count;
        }

        if (count > 0) D3D11.DrawIndexed(context, count, first);
    }

    private static (List<uint> Corners, float Low, float High) Make(LandAround land, int left, int top)
    {
        var heights = land.Heights;
        var (right, bottom) = (Math.Min(left + BlockSize, heights.Columns - 1), Math.Min(top + BlockSize, heights.Rows - 1));
        var (low, high) = (float.MaxValue, float.MinValue);
        var hasHole = false;
        for (var row = top; row <= bottom; row++)
        for (var column = left; column <= right; column++)
        {
            var height = heights[column, row];
            if (float.IsNaN(height)) hasHole = true;
            else (low, high) = (MathF.Min(low, height), MathF.Max(high, height));
        }

        if (low > high) return ([], 0, 0);

        if (!hasHole && low.Equals(high) && IsLevelAround()) return ([At(left, top), At(right, top), At(left, bottom), At(left, bottom), At(right, top), At(right, bottom)], low, high);

        var corners = new List<uint>((right - left) * (bottom - top) * 6);
        for (var row = top; row < bottom; row++)
        for (var column = left; column < right; column++)
        {
            if (hasHole && float.IsNaN(heights[column, row] + heights[column + 1, row] + heights[column, row + 1] + heights[column + 1, row + 1])) continue;

            corners.AddRange([At(column, row), At(column + 1, row), At(column, row + 1), At(column, row + 1), At(column + 1, row), At(column + 1, row + 1)]);
        }

        return (corners, low, high);

        uint At(int column, int row) => (uint) ((row * heights.Columns) + column);

        // the edges lean when the ground goes up or down right behind them
        bool IsLevelAround()
        {
            for (var i = -1; i <= BlockSize + 1; i++)
                if (Differs(left + i, top - 1) || Differs(left + i, bottom + 1) || Differs(left - 1, top + i) || Differs(right + 1, top + i)) return false;
            return !land.HasNeighbours || IsLevelNextDoor();
        }

        // and at the land's own border, when the one next to it does
        bool IsLevelNextDoor()
        {
            var (across, down) = (heights.ColumnSpacing, heights.RowSpacing);
            for (var column = left; column <= right; column++)
                if ((top == 0 && Leans(column * across, -down)) || (bottom == heights.Rows - 1 && Leans(column * across, (bottom + 1) * down))) return false;
            for (var row = top; row <= bottom; row++)
                if ((left == 0 && Leans(-across, row * down)) || (right == heights.Columns - 1 && Leans((right + 1) * across, row * down))) return false;
            return true;
        }

        bool Leans(float x, float z) => land.GroundAt(x, z) is var height && !float.IsNaN(height) && MathF.Abs(height - (low * heights.UnitHeight)) > 0.001f;

        bool Differs(int column, int row) => heights[column, row] is var height && !float.IsNaN(height) && !height.Equals(low);
    }

    public void Dispose()
    {
        D3D11.Release(ref _points);
        D3D11.Release(ref _corners);
    }
}
