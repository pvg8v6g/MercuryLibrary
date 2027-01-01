using System.Numerics;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// The stones along the edges of high ground that fall away from the camera. Without them there'd be nothing to see where
/// high grass ends and the low grass behind it begins. Where they stand only depends on the ground around them, so they stay
/// put while land is painted somewhere else. Lengths here are in tiles, x going east and y south from the land's corner.
/// </summary>
internal sealed class LandRim
{
    #region Constants

    // the steps between the places looked at
    private const float Cell = 0.125f;

    // how many of them are looked at over the border, so that a cliff crossing it is the same line on both sides
    private const int Edge = (int) (LandAround.Reach / Cell) - 1;

    // ground that rises more than this for every tile is the cliff's face
    private const float Steep = 1.1f;

    // at least as far apart as this are the joints between two stones
    private const float Apart = 0.26f;

    private const int Around = 20, Rows = 8;

    // the marks the shader knows stones by
    private const float IsStone = 2;

    #endregion

    #region Fields

    private readonly LandAround _land;
    private readonly float _tile;
    private readonly int _across, _down;
    private readonly float[] _high, _slope;

    #endregion

    #region Structures

    // a spot on the edge: which way is down from it, how much of a stone belongs there, 0 to 1, and how soon it's a joint
    private readonly record struct Spot(Vector2 At, Vector2 Out, float Amount, float Rank);

    #endregion

    private LandRim(LandAround land)
    {
        (_land, _tile) = (land, land.Tile);
        (_across, _down) = ((int) (land.Heights.Width / _tile / Cell) + 1 + (Edge * 2), (int) (land.Heights.Depth / _tile / Cell) + 1 + (Edge * 2));
        var sampled = new float[_across * _down];
        Parallel.For(0, _down, y =>
        {
            for (var x = 0; x < _across; x++) sampled[(y * _across) + x] = HighAt(new Vector2(x - Edge, y - Edge) * Cell);
        });
        _high = new float[sampled.Length];
        _slope = new float[sampled.Length];
        Parallel.For(0, _down, y =>
        {
            for (var x = 0; x < _across; x++)
            {
                var sum = 0f;
                for (var j = -1; j <= 1; j++)
                for (var i = -1; i <= 1; i++) sum += sampled[(Math.Clamp(y + j, 0, _down - 1) * _across) + Math.Clamp(x + i, 0, _across - 1)];
                _high[(y * _across) + x] = sum / 9;
            }
        });
        Parallel.For(0, _down, y =>
        {
            for (var x = 0; x < _across; x++) _slope[(y * _across) + x] = Rise(x, y).Length();
        });
    }

    /// <summary>The stones of a land: their points in map pixels as its own are, and a list of corners for each.</summary>
    public static (List<TerrainParts.Vertex> Points, List<uint[]> Stones) Make(LandAround land)
    {
        List<TerrainParts.Vertex> points = [];
        List<uint[]> stones = [];
        var rim = new LandRim(land);
        if (rim._high.Max() - rim._high.Min() < 0.3f) return (points, stones);

        foreach (var line in rim.Edges())
        {
            var spots = rim.Looked(line);
            for (var from = 0; from < spots.Length; from++)
            {
                if (spots[from].Amount <= 0.2f) continue;

                var to = from;
                while (to + 1 < spots.Length && spots[to + 1].Amount > 0.2f) to++;
                rim.Place(spots.AsSpan(from, to - from + 1), points, stones);
                from = to;
            }
        }

        return (points, stones);
    }

    #region Ground

    private float HighAt(Vector2 at)
    {
        var high = _land.GroundAt(at.X * _tile, at.Y * _tile);

        // past the end of the world it goes on as it is there
        if (float.IsNaN(high)) high = _land.GroundAt(Math.Clamp(at.X * _tile, 0, _land.Heights.Width), Math.Clamp(at.Y * _tile, 0, _land.Heights.Depth));
        return float.IsNaN(high) ? 0 : high / _tile;
    }

    private bool IsRock(Vector2 at) => _land.IsRock(at.X * _tile, at.Y * _tile);

    // which way is up, and how much for every tile
    private Vector2 Rise(int x, int y)
    {
        var (west, east, north, south) = (Math.Max(0, x - 1), Math.Min(_across - 1, x + 1), Math.Max(0, y - 1), Math.Min(_down - 1, y + 1));
        return new Vector2((_high[(y * _across) + east] - _high[(y * _across) + west]) / Math.Max(1, east - west), (_high[(south * _across) + x] - _high[(north * _across) + x]) / Math.Max(1, south - north)) / Cell;
    }

    private Vector2 RiseAt(Vector2 at)
    {
        var (x, y) = (Math.Clamp((at.X / Cell) + Edge, 0, _across - 1.001f), Math.Clamp((at.Y / Cell) + Edge, 0, _down - 1.001f));
        var (left, top) = ((int) x, (int) y);
        return Vector2.Lerp(Vector2.Lerp(Rise(left, top), Rise(left + 1, top), x - left), Vector2.Lerp(Rise(left, top + 1), Rise(left + 1, top + 1), x - left), y - top);
    }

    #endregion

    #region Edges

    // the lines between level ground and steep ground, each from one end to the other
    private List<List<Vector2>> Edges()
    {
        // a line crosses a cell from one of its sides to another. A side is known by the place it starts at and whether it goes down
        Dictionary<int, List<int>> next = [];
        for (var y = 0; y < _down - 1; y++)
        for (var x = 0; x < _across - 1; x++)
        {
            var i = (y * _across) + x;
            var (a, b, c, d) = (_slope[i] > Steep, _slope[i + 1] > Steep, _slope[i + _across + 1] > Steep, _slope[i + _across] > Steep);
            if (a == b && b == c && c == d) continue;

            var (top, right, bottom, left) = (i * 2, ((i + 1) * 2) + 1, (i + _across) * 2, (i * 2) + 1);
            if (a != b && b != c && c != d)
            {
                Join(top, right);
                Join(bottom, left);
                continue;
            }

            Span<int> sides = [a != b ? top : -1, b != c ? right : -1, c != d ? bottom : -1, d != a ? left : -1];
            var (first, second) = (-1, -1);
            foreach (var side in sides)
            {
                if (side < 0) continue;

                if (first < 0) first = side;
                else second = side;
            }

            Join(first, second);
        }

        List<List<Vector2>> lines = [];
        HashSet<int> seen = [];
        foreach (var start in next.Keys.Where(x => next[x].Count == 1).Concat(next.Keys).ToArray())
        {
            if (!seen.Add(start)) continue;

            var (line, at) = (new List<Vector2> { PlaceOf(start) }, start);
            while (next[at].FindIndex(x => !seen.Contains(x)) is var i and >= 0)
            {
                at = next[at][i];
                seen.Add(at);
                line.Add(PlaceOf(at));
            }

            // one that goes round ends where it started
            if (line.Count > 3 && next[at].Contains(start)) line.Add(line[0]);
            if (line.Count <= 5) continue;

            // the steep ground is always on the same side, whichever end it was found from
            var (way, side) = (line[1] - line[0], start % 2 == 1 ? Vector2.UnitY : Vector2.UnitX);
            if (_slope[start / 2] > Steep) side = -side;
            if ((way.X * side.Y) - (way.Y * side.X) < 0) line.Reverse();
            lines.Add(line);
        }

        return lines;

        void Join(int from, int to)
        {
            Add(from, to);
            Add(to, from);
        }

        void Add(int from, int to)
        {
            if (!next.TryGetValue(from, out var all)) next[from] = all = new List<int>(2);
            all.Add(to);
        }

        Vector2 PlaceOf(int side)
        {
            var (i, goesDown) = (side / 2, side % 2 == 1);
            var (here, there) = (_slope[i], _slope[goesDown ? i + _across : i + 1]);
            var part = Math.Clamp((Steep - here) / (there - here), 0, 1);
            return new Vector2((i % _across) - Edge + (goesDown ? 0 : part), (i / _across) - Edge + (goesDown ? part : 0)) * Cell;
        }
    }

    // the line made smooth, with the spots along it. They're where the line crosses the cells' sides, which is the same on
    // either side of a border
    private Spot[] Looked(List<Vector2> line)
    {
        Vector2[] smooth = [.. line];
        for (var pass = 0; pass < 6; pass++)
        {
            var before = (Vector2[]) smooth.Clone();
            for (var i = 1; i < smooth.Length - 1; i++) smooth[i] = (before[i - 1] + (before[i] * 2) + before[i + 1]) / 4;
        }

        Spot[] spots = [.. smooth.Select((x, i) => Look(x, Random(line[i], 0)))];

        // neighbours agree on which way is out and how big a stone is
        var all = (Spot[]) spots.Clone();
        for (var i = 0; i < all.Length; i++)
        {
            var (way, amount, count) = (Vector2.Zero, 0f, 0);
            for (var k = Math.Max(0, i - 4); k <= Math.Min(all.Length - 1, i + 4); k++) (way, amount, count) = (way + spots[k].Out, amount + spots[k].Amount, count + 1);
            all[i] = spots[i] with { Out = way.LengthSquared() > 0.0001f ? Vector2.Normalize(way) : spots[i].Out, Amount = amount / count };
        }

        return all;
    }

    private Spot Look(Vector2 at, float rank)
    {
        var rise = RiseAt(at);
        if (rise.LengthSquared() < 0.0001f) return new Spot(at, Vector2.Zero, 0, rank);

        var away = -Vector2.Normalize(rise);

        // a little down the face, where a slope the top has of its own, as a ramp does, hardly counts
        var face = RiseAt(at + (away * 0.2f));
        if (face.LengthSquared() > rise.LengthSquared()) away = -Vector2.Normalize(face);
        var here = HighAt(at);

        // the top of the cliff and not its foot, and level ground on it rather than more rock
        if (RiseAt(at + (away * Cell)).LengthSquared() < RiseAt(at - (away * Cell)).LengthSquared()) return new Spot(at, away, 0, rank);

        if (IsRock(at - (away * 0.55f)) && IsRock(at - (away * 0.8f))) return new Spot(at, away, 0, rank);

        var (low, back) = (MathF.Min(HighAt(at + (away * 0.6f)), HighAt(at + away)), HighAt(at - (away * 0.9f)) - here);
        var amount = Share(here - low, 0.05f, 0.5f) * (1 - Share(MathF.Abs(back), 0.35f, 0.6f)) * Share(-away.Y, -0.35f, -0.05f);
        return new Spot(at, away, amount, rank);

        static float Share(float x, float from, float to) => Math.Clamp((x - from) / (to - from), 0, 1);
    }

    #endregion

    #region Stones

    // side by side along one edge
    private void Place(ReadOnlySpan<Spot> spots, List<TerrainParts.Vertex> points, List<uint[]> stones)
    {
        var along = new float[spots.Length];
        for (var i = 1; i < along.Length; i++) along[i] = along[i - 1] + Vector2.Distance(spots[i - 1].At, spots[i].At);
        if (along[^1] < 0.3f) return;

        // the joints between them: each place on the ground has its own rank, and those ahead of everything close by are joints
        List<int> joints = [0];
        for (var i = 1; i < spots.Length - 1; i++)
        {
            if (along[i] < Apart || along[^1] - along[i] < Apart) continue;

            var isFirst = true;
            for (var k = i - 1; k >= 0 && along[i] - along[k] < Apart && isFirst; k--) isFirst = spots[k].Rank < spots[i].Rank;
            for (var k = i + 1; k < spots.Length && along[k] - along[i] < Apart && isFirst; k++) isFirst = spots[k].Rank < spots[i].Rank;
            if (isFirst) joints.Add(i);
        }

        joints.Add(spots.Length - 1);
        for (var i = 0; i < joints.Count - 1; i++)
        {
            // a very long one is two
            var (from, length) = (joints[i], joints[i + 1] - joints[i]);
            var parts = Math.Max(1, (int) MathF.Ceiling((along[joints[i + 1]] - along[from]) / 1.05f));
            for (var k = 0; k < parts; k++)
            {
                var (a, b) = (from + (length * k / parts), from + (length * (k + 1) / parts));
                if (along[b] - along[a] > 0.15f && IsOwn(spots[(a + b) / 2].At)) Stone(spots[a], spots[(a + b) / 2], spots[b], a == 0 ? Beyond(spots[0]) : b == spots.Length - 1 ? Beyond(spots[^1]) : 0.1f, points, stones);
            }
        }
    }

    // one on the border belongs to one of the two lands
    private bool IsOwn(Vector2 at) => at.X >= 0 && at.Y >= 0 && at.X * _tile < _land.Heights.Width && at.Y * _tile < _land.Heights.Depth;

    // where the cliff runs out into the ground the last stone goes on over its tip. Where it only turns to the front it stops short, or it'd hang over the face
    private float Beyond(Spot end) => HighAt(end.At) - HighAt(end.At + (end.Out * 0.6f)) < 0.5f ? 0.22f : -0.06f;

    private void Stone(Spot first, Spot middle, Spot last, float beyond, List<TerrainParts.Vertex> points, List<uint[]> stones)
    {
        var along = last.At - first.At;
        var length = along.Length();
        if (length < 0.1f) return;

        along /= length;
        var away = new Vector2(along.Y, -along.X);
        if (Vector2.Dot(away, middle.Out) < 0) away = -away;
        float One(int k) => Random(middle.At, k);

        // well into its neighbours, or over the end of the cliff, and its back just over the cliff
        var size = 0.4f + (0.6f * middle.Amount);
        var (half, deep, tall) = ((length / 2) + beyond, (0.15f + (0.06f * One(1)) + (0.06f * length)) * size, (0.09f + (0.2f * One(2)) + (0.08f * length)) * size);
        var at = ((first.At + last.At) / 2 * 0.5f) + (middle.At * 0.5f) + (away * (0.07f * One(7)));
        var inside = middle.Out * 0.16f;
        var (start, end) = (HighAt(first.At - inside), HighAt(last.At - inside));
        var (turn, lean) = ((One(3) - 0.5f) * 0.25f, (One(4) - 0.5f) * 0.3f);

        // flat faces, like the slabs of the cliff below
        var cuts = new (Vector3 Way, float At)[7];
        for (var i = 0; i < cuts.Length; i++)
        {
            var (round, up) = ((i + One(10 + i)) * MathF.Tau / cuts.Length, 0.15f + (0.8f * One(20 + i)));
            cuts[i] = (new Vector3(MathF.Cos(round) * MathF.Sqrt(1 - (up * up)), MathF.Sin(round) * MathF.Sqrt(1 - (up * up)), up), 0.66f + (0.2f * One(30 + i)));
        }

        var made = new Vector3[(Rows * Around) + 1];
        for (var row = 0; row < Rows; row++)
        {
            // the lowest row is deep in the ground
            var up = Math.Max(0, row - 1) / (float) (Rows - 1);
            var (wide, high) = (MathF.Pow(MathF.Cos(up * MathF.PI / 2), 0.55f), MathF.Sin(up * MathF.PI / 2));
            for (var i = 0; i < Around; i++)
            {
                var round = i * MathF.Tau / Around;
                var (c, s) = (MathF.Cos(round), MathF.Sin(round));
                var spot = Cut(new Vector3(MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 0.7f) * wide, MathF.Sign(s) * MathF.Pow(MathF.Abs(s), 0.7f) * wide, high));
                made[(row * Around) + i] = Laid(row == 0 ? spot with { Z = -0.35f / tall } : spot);
            }
        }

        made[^1] = Laid(Cut(Vector3.UnitZ));
        var facing = new Vector3[made.Length];
        var corners = new List<uint>(((Rows - 1) * Around * 6) + (Around * 3));
        for (var row = 0; row < Rows - 1; row++)
        for (var i = 0; i < Around; i++)
        {
            var (a, b) = ((row * Around) + i, (row * Around) + ((i + 1) % Around));
            Add(a, b, a + Around);
            Add(b, b + Around, a + Around);
        }

        for (var i = 0; i < Around; i++) Add(((Rows - 1) * Around) + i, ((Rows - 1) * Around) + ((i + 1) % Around), made.Length - 1);
        var offset = (uint) points.Count;
        for (var i = 0; i < made.Length; i++)
        {
            // dark in the joints
            var flat = new Vector2(made[i].X / _tile, made[i].Z / _tile) - at;
            var joint = Math.Clamp(((MathF.Abs(Vector2.Dot(flat, along)) / half) - 0.7f) / 0.4f, 0, 1);
            points.Add(new TerrainParts.Vertex(made[i], Vector3.Normalize(facing[i]), new TerrainHeights.Borrowed(joint, IsStone)));
        }

        stones.Add([.. corners.Select(x => x + offset)]);
        return;

        Vector3 Cut(Vector3 x)
        {
            foreach (var (way, far) in cuts) x -= way * MathF.Max(0, Vector3.Dot(x, way) - far);
            return x;
        }

        Vector3 Laid(Vector3 x) => Put(x.X * half, (x.Y * deep) + (x.X * half * turn), x.Z * tall * (x.Z > 0 ? 1 + (lean * x.X) : 1));

        Vector3 Put(float x, float y, float z)
        {
            var flat = at + (along * x) + (away * y);
            return new Vector3(flat.X, float.Lerp(start, end, Math.Clamp((x / length) + 0.5f, 0, 1)) + z, flat.Y) * _tile;
        }

        // the faces look away from its middle, whichever way round its corners go
        void Add(int a, int b, int c)
        {
            var normal = Vector3.Cross(made[b] - made[a], made[c] - made[a]);
            var core = new Vector3(at.X * _tile, ((start + end) / 2 * _tile) - (0.1f * _tile), at.Y * _tile);
            if (Vector3.Dot(normal, ((made[a] + made[b] + made[c]) / 3) - core) < 0) normal = -normal;
            facing[a] += normal;
            facing[b] += normal;
            facing[c] += normal;
            corners.AddRange([(uint) a, (uint) b, (uint) c]);
        }
    }

    // the same number for the same place in the world, whichever map it's on
    private float Random(Vector2 at, int k)
    {
        at = (at + _land.Origin) / 0.025f;
        var h = ((uint) (int) MathF.Round(at.X) * 0x9E3779B1u) ^ ((uint) (int) MathF.Round(at.Y) * 0x85EBCA77u) ^ ((uint) k * 0xC2B2AE3Du);
        h = (h ^ (h >> 15)) * 0x2C1B3C6Du;
        h = (h ^ (h >> 12)) * 0x297A2D39u;
        return ((h ^ (h >> 15)) >> 8) / 16777216f;
    }

    #endregion
}
