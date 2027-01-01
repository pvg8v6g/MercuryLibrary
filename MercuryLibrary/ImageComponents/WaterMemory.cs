namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Remembers when a body of water last covered each height, so what it leaves can dry by how long it has been out of the
/// water: the highest first, however fast or unevenly the level fell.
/// </summary>
internal sealed class WaterMemory
{
    #region Fields

    // a level, when the water got there and when it left, highest and oldest first. The last is the level now
    private readonly List<(float Level, double Reached, double Left)> _marks = [];

    #endregion

    #region Methods

    // the level at this moment. Marks older than this many seconds are dry and forgotten
    public void Update(float level, double now, double longest)
    {
        // a clock that went back (the water shown on another canvas) takes the marks with it
        if (_marks.Count > 0 && _marks[^1].Left > now)
        {
            var back = _marks[^1].Left - now;
            for (var i = 0; i < _marks.Count; i++) _marks[i] = (_marks[i].Level, _marks[i].Reached - back, _marks[i].Left - back);
        }

        // water standing still has been there since it got there, rising water covers what it reaches
        var reached = _marks.Count > 0 && Math.Abs(_marks[^1].Level - level) < 0.00001f ? _marks[^1].Reached : now;
        while (_marks.Count > 0 && _marks[^1].Level <= level) _marks.RemoveAt(_marks.Count - 1);
        _marks.Add((level, reached, now));

        // one dry mark is kept, for the heights between it and the next
        var dry = 0;
        while (dry + 1 < _marks.Count && now - _marks[dry + 1].Left >= longest) dry++;
        if (dry > 0) _marks.RemoveRange(0, dry);
    }

    // how wet something this high is that dries over this many seconds: 1 under water or just out of it, 0 dry
    public float WetnessAt(float height, double drySeconds)
    {
        if (_marks.Count == 0 || height > _marks[0].Level) return 0.0f;
        if (height <= _marks[^1].Level) return 1.0f;
        if (drySeconds <= 0.0) return 0.0f;

        // the last mark at or above it, then the time the falling water passed it on the way to the next
        var low = 0;
        var high = _marks.Count - 1;
        while (high - low > 1)
        {
            var middle = (low + high) / 2;
            if (_marks[middle].Level >= height) low = middle;
            else high = middle;
        }

        var (above, _, left) = _marks[low];
        var (below, reached, _) = _marks[high];
        var passed = left + ((reached - left) * (above - height) / Math.Max(above - below, 0.00001f));
        return (float) Math.Clamp(1.0 - ((_marks[^1].Left - passed) / drySeconds), 0.0, 1.0);
    }

    // the highest that's still wet, the level itself when nothing above it is
    public float WetTop(double drySeconds)
    {
        if (_marks.Count == 0) return float.MinValue;

        var now = _marks[^1].Left;
        if (drySeconds <= 0.0) return _marks[^1].Level;
        for (var i = 0; i < _marks.Count; i++)
        {
            if (now - _marks[i].Left >= drySeconds) continue;
            if (i == 0) return _marks[0].Level;

            var (above, _, left) = _marks[i - 1];
            var (below, reached, _) = _marks[i];
            var t = Math.Clamp((now - drySeconds - left) / Math.Max(reached - left, 0.00001), 0.0, 1.0);
            return (float) (above + ((below - above) * t));
        }

        return _marks[^1].Level;
    }

    #endregion
}
