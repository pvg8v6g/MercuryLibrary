using System.Runtime.InteropServices;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// The real waves on a <see cref="Water"/>: the surface as a grid of heights, one every <see cref="Cell"/> map pixels,
/// stepped 60 times a second with the wave equation. Each point is pulled toward its neighbours, so anything pushing
/// the surface sends waves out that travel, cross each other and die away. Dry land stops them, and they're soaked up
/// over the last few cells before a shore (and the map's edge) instead of bouncing about forever.
/// </summary>
internal sealed class WaterWaves
{
    #region Constants

    // map pixels between two points of the grid
    public const float Cell = 2.0f;

    // how far a wave moves in a step, squared and in cells: about 66 map pixels a second. Pull + 2 * Thickness must stay
    // at or under 0.5 or the waves grow without end
    private const float Pull = 0.30f;

    // how much faster small, choppy ripples lose their energy than long waves (like real water): the chop where a falls
    // lands calms close to it, while a dropped stone's wider waves still cross the water
    private const float Thickness = 0.095f;

    // how much is kept each step out on the open water, and how many cells before a shore soak a wave up
    private const float Keep = 0.996f;
    private const int Sponge = 5;

    private const double StepSeconds = 1.0 / 60.0;
    private const int MaxSteps = 4;

    // below this everywhere, the water has settled and nothing needs stepping or drawing
    private const float Settled = 0.002f;

    #endregion

    #region Fields

    private float[] _height = [];
    private float[] _previous = [];
    private float[] _next = [];
    private float[] _keep = [];
    private bool[] _wet = [];
    private Half[] _pixels = [];
    private readonly List<Impact> _impacts = [];
    private double _lastSeconds = -1.0;
    private double _owed;
    private float _peak;

    #endregion

    #region Properties

    public int Columns { get; private set; }

    public int Rows { get; private set; }

    // whether there are waves to draw (or anything making them)
    public bool Moving { get; private set; }

    #endregion

    #region Methods

    // a new grid for water this big (map pixels): flat and still
    public void Resize(float width, float height)
    {
        Columns = Math.Max(1, (int) Math.Ceiling(width / Cell));
        Rows = Math.Max(1, (int) Math.Ceiling(height / Cell));
        var count = Columns * Rows;
        _height = new float[count];
        _previous = new float[count];
        _next = new float[count];
        _keep = new float[count];
        _wet = new bool[count];
        _pixels = new Half[count * 4];
        _peak = 0;
        Moving = false;
    }

    // which cells are water (isWet(x, y) in map pixels), and how much each keeps: less in the last cells before a shore
    public void SetWet(Func<float, float, bool> isWet)
    {
        var count = Columns * Rows;
        if (count == 0) return;

        for (var y = 0; y < Rows; y++)
        {
            for (var x = 0; x < Columns; x++)
            {
                var i = (y * Columns) + x;
                var edge = x == 0 || y == 0 || x == Columns - 1 || y == Rows - 1;
                _wet[i] = !edge && isWet((x + 0.5f) * Cell, (y + 0.5f) * Cell);
                if (_wet[i]) continue;

                _height[i] = 0;
                _previous[i] = 0;
            }
        }

        // cells from the nearest dry one, two passes, capped at the sponge's width
        var distance = new int[count];
        for (var i = 0; i < count; i++) distance[i] = _wet[i] ? Sponge : 0;
        for (var y = 1; y < Rows; y++)
        {
            for (var x = 1; x < Columns; x++)
            {
                var i = (y * Columns) + x;
                distance[i] = Math.Min(distance[i], Math.Min(distance[i - 1], distance[i - Columns]) + 1);
            }
        }

        for (var y = Rows - 2; y >= 0; y--)
        {
            for (var x = Columns - 2; x >= 0; x--)
            {
                var i = (y * Columns) + x;
                distance[i] = Math.Min(distance[i], Math.Min(distance[i + 1], distance[i + Columns]) + 1);
            }
        }

        for (var i = 0; i < count; i++)
        {
            var t = (float) distance[i] / Sponge;
            _keep[i] = 0.82f + ((Keep - 0.82f) * t * t);
        }
    }

    // presses the surface down (or up, negative) by `amount` at a point (map pixels), over `radius`, and lets it go: a
    // dent left like this springs back and sends a ring of waves out, the way something dropped in does
    public void Dent(float x, float y, float radius, float amount) => Press(x, y, radius, amount, true);

    /// <summary>
    /// Something falling in at a point (map pixels): over `seconds` it presses a bowl into the water, `depth` deep in the
    /// middle and `radius` across, then lets go, so the hollow collapses and the waves come out of it.
    /// </summary>
    public void Strike(float x, float y, float radius, float depth, float seconds)
    {
        if (_height.Length == 0 || radius <= 0 || depth <= 0) return;

        _impacts.Add(new Impact(x, y, radius, depth, Math.Max(1, (int) Math.Round(seconds / StepSeconds))));
        Moving = true;
    }

    // gives the surface a downward shove at a point: done every step, it keeps the water there heaving (water pouring in)
    public void Shove(float x, float y, float radius, float amount) => Press(x, y, radius, amount, false);

    private void Press(float x, float y, float radius, float amount, bool dent)
    {
        if (_height.Length == 0 || radius <= 0) return;

        var r = Math.Max(radius / Cell, 0.75f);
        var cx = (x / Cell) - 0.5f;
        var cy = (y / Cell) - 0.5f;
        var x0 = Math.Max(1, (int) MathF.Floor(cx - (r * 2)));
        var x1 = Math.Min(Columns - 2, (int) MathF.Ceiling(cx + (r * 2)));
        var y0 = Math.Max(1, (int) MathF.Floor(cy - (r * 2)));
        var y1 = Math.Min(Rows - 2, (int) MathF.Ceiling(cy + (r * 2)));
        for (var gy = y0; gy <= y1; gy++)
        {
            for (var gx = x0; gx <= x1; gx++)
            {
                var i = (gy * Columns) + gx;
                if (!_wet[i]) continue;

                var dx = (gx - cx) / r;
                var dy = (gy - cy) / r;
                var push = amount * MathF.Exp(-((dx * dx) + (dy * dy)) * 1.5f);
                _height[i] -= push;
                if (dent) _previous[i] -= push;
            }
        }

        Moving = true;
    }

    // steps the waves on to `seconds` on the canvas clock, calling `sources` before each step for whatever keeps
    // pushing the water (a waterfall). Returns whether anything is moving
    public bool Update(double seconds, Action? sources)
    {
        if (_height.Length == 0) return false;
        if (_lastSeconds < 0) _lastSeconds = seconds;
        _owed = Math.Min(_owed + Math.Max(0, seconds - _lastSeconds), StepSeconds * MaxSteps);
        _lastSeconds = seconds;
        if (sources is not null || _impacts.Count > 0) Moving = true;
        if (!Moving) return false;

        var steps = 0;
        while (_owed >= StepSeconds && steps < MaxSteps)
        {
            sources?.Invoke();
            PressImpacts();
            Step();
            _owed -= StepSeconds;
            steps++;
        }

        if (sources is null && _impacts.Count == 0 && _peak < Settled)
        {
            Array.Clear(_height);
            Array.Clear(_previous);
            Moving = false;
        }

        return Moving;
    }

    // whatever is falling in holds the water down in its bowl, deeper each step as it goes in (easing in fast and
    // settling), and lets go once it's in
    private void PressImpacts()
    {
        for (var n = _impacts.Count - 1; n >= 0; n--)
        {
            var impact = _impacts[n];
            impact.Step++;
            var t = Math.Min(1.0f, (float) impact.Step / impact.Steps);
            var sink = impact.Depth * (1.0f - ((1.0f - t) * (1.0f - t)));
            var r = Math.Max(impact.Radius / Cell, 0.75f);
            var cx = (impact.X / Cell) - 0.5f;
            var cy = (impact.Y / Cell) - 0.5f;
            var x0 = Math.Max(1, (int) MathF.Floor(cx - (r * 1.6f)));
            var x1 = Math.Min(Columns - 2, (int) MathF.Ceiling(cx + (r * 1.6f)));
            var y0 = Math.Max(1, (int) MathF.Floor(cy - (r * 1.6f)));
            var y1 = Math.Min(Rows - 2, (int) MathF.Ceiling(cy + (r * 1.6f)));
            for (var gy = y0; gy <= y1; gy++)
            {
                for (var gx = x0; gx <= x1; gx++)
                {
                    var i = (gy * Columns) + gx;
                    if (!_wet[i]) continue;

                    // a smooth bowl: deepest in the middle, rising to the water's level at its edge
                    var dx = (gx - cx) / r;
                    var dy = (gy - cy) / r;
                    var d2 = (dx * dx) + (dy * dy);
                    if (d2 >= 1.0f) continue;

                    var bowl = (1.0f - d2) * (1.0f - d2);
                    var target = -sink * bowl;
                    if (_height[i] > target) _height[i] = target;
                }
            }

            if (impact.Step >= impact.Steps) _impacts.RemoveAt(n);
        }
    }

    private void Step()
    {
        var columns = Columns;
        var height = _height;
        var previous = _previous;
        var next = _next;
        var peak = 0.0f;
        for (var y = 1; y < Rows - 1; y++)
        {
            var row = y * columns;
            for (var x = 1; x < columns - 1; x++)
            {
                var i = row + x;
                if (!_wet[i])
                {
                    next[i] = 0;
                    continue;
                }

                // a dry neighbour is a wall: it pushes back as hard as this point does
                var c = height[i];
                var pc = previous[i];
                var l = i - 1;
                var r = i + 1;
                var u = i - columns;
                var d = i + columns;
                var bend = (_wet[l] ? height[l] : c) + (_wet[r] ? height[r] : c) + (_wet[u] ? height[u] : c) +
                           (_wet[d] ? height[d] : c) - (4 * c);
                var bendBefore = (_wet[l] ? previous[l] : pc) + (_wet[r] ? previous[r] : pc) + (_wet[u] ? previous[u] : pc) +
                                 (_wet[d] ? previous[d] : pc) - (4 * pc);
                var value = ((2 * c) - pc + (Pull * bend) + (Thickness * (bend - bendBefore))) * _keep[i];
                next[i] = value;
                peak = Math.Max(peak, Math.Abs(value));
            }
        }

        // turn the buffers: the new heights become the current ones
        _previous = height;
        _height = next;
        _next = previous;
        _peak = peak;
    }

    // the heights as a picture: red is 0.5 plus a sixteenth of the height (so -8 to 8 fits), one pixel a cell
    public byte[] Pixels()
    {
        var count = Columns * Rows;
        for (var i = 0; i < count; i++)
        {
            _pixels[(i * 4) + 0] = (Half) Math.Clamp(0.5f + (_height[i] * 0.0625f), 0.0f, 1.0f);
            _pixels[(i * 4) + 3] = (Half) 1.0f;
        }

        return MemoryMarshal.AsBytes(_pixels.AsSpan()).ToArray();
    }

    #endregion

    #region Types

    private sealed class Impact(float x, float y, float radius, float depth, int steps)
    {
        public float X => x;
        public float Y => y;
        public float Radius => radius;
        public float Depth => depth;
        public int Steps => steps;
        public int Step { get; set; }
    }

    #endregion
}
