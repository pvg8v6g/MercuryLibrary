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

    public LandShape(IntPtr device, TerrainHeights heights, TerrainImage? cover, float pixelsPerTile, Vector2 origin)
    {
        Heights = heights;
        var (across, down) = ((heights.Columns + BlockSize - 2) / BlockSize, (heights.Rows + BlockSize - 2) / BlockSize);
        var made = new (List<uint> Corners, float Low, float High)[across * down];
        Parallel.For(0, made.Length, i => made[i] = Make(heights, i % across * BlockSize, i / across * BlockSize));

        _blocks = new Block[made.Length];
        var (stonePoints, stones) = LandRim.Make(heights, cover, pixelsPerTile, origin);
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

    private static (List<uint> Corners, float Low, float High) Make(TerrainHeights heights, int left, int top)
    {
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
            return true;
        }

        bool Differs(int column, int row) => heights[column, row] is var height && !float.IsNaN(height) && !height.Equals(low);
    }

    public void Dispose()
    {
        D3D11.Release(ref _points);
        D3D11.Release(ref _corners);
    }
}
