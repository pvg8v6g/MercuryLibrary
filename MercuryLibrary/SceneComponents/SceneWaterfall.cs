using System.Numerics;
using MercuryLibrary.ImageComponents;
using Windows.Foundation;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// Water coming down in a <see cref="Scene"/>, with the look a <see cref="Waterfall"/> has on a flat canvas. The
/// <see cref="Waterfall"/> says what it's like: how fast, how much, its colours and its <see cref="Waterfall.Mist"/>. Its place
/// and its size come from the edge it goes over and how far it falls.
/// </summary>
public sealed class SceneWaterfall(Waterfall falls)
{
    // how tall something upright looks for every pixel of its height, with the camera 30 degrees down
    private const float Upright = 0.866f;

    private SceneCard? _mist;

    public Waterfall Falls => falls;

    /// <summary>The left end of the edge it goes over, for whoever stands before it. It's as high as the water above.</summary>
    public Vector3 Left { get; set; }

    public Vector3 Right { get; set; }

    /// <summary>
    /// How an edge that isn't straight and level goes, in tiles from the line between <see cref="Left"/> and <see cref="Right"/>: as many
    /// spots as you like, evenly spaced from one end to the other. Empty is a straight one. The foot stays straight.
    /// </summary>
    public IReadOnlyList<Vector3> Edge { get; set; } = [];

    /// <summary>How many tiles it falls, to the surface of the water below.</summary>
    public float Drop { get; set; } = 1;

    /// <summary>How many tiles from the edge it comes down.</summary>
    public float Out { get; set; } = 0.35f;

    /// <summary>How many tiles nearer to the camera it counts as being, so that rough rock behind it doesn't come through.</summary>
    public float Nearer { get; set; } = 0.25f;

    public float PixelsPerTile { get; set; } = 48;

    /// <summary>The water it comes down into, which heaves where it does.</summary>
    public SceneWater? Into
    {
        get;
        set
        {
            if (ReferenceEquals(field, value)) return;

            field?.Water.RemoveChop(this);
            field = value;
        }
    }

    public bool HasMist { get; set; } = true;

    public bool IsShown { get; set; } = true;

    // from it to whoever stands before it
    internal Vector3 Forward
    {
        get
        {
            var along = Right - Left;
            var way = new Vector3(along.Y, -along.X, 0);
            return way.LengthSquared() > 0 ? Vector3.Normalize(way) : -Vector3.UnitY;
        }
    }

    // how far the edge is from the line at a part of the way along it, 0 to 1
    internal Vector3 EdgeAt(float part)
    {
        if (Edge.Count == 0) return Vector3.Zero;

        var at = part * (Edge.Count - 1);
        var before = Math.Min((int) at, Edge.Count - 1);
        return Vector3.Lerp(Edge[before], Edge[Math.Min(before + 1, Edge.Count - 1)], at - before);
    }

    internal Vector3 Foot => ((Left + Right) / 2) + (Forward * Out) - (Vector3.UnitZ * Drop);

    // how far down the picture of it each row of it is, in map pixels from the edge, and where it lies from there in the world
    internal List<(float Down, Vector3 From)> Rows()
    {
        var (forward, flat, tall) = (Forward, SceneWater.UsualFlat * PixelsPerTile, Drop * PixelsPerTile * Upright);
        List<(float, Vector3)> rows = [(-falls.Approach, (-forward * (falls.Approach / flat)) + (Vector3.UnitZ * 0.03f)), (0, Vector3.UnitZ * 0.03f)];
        const int steps = 8;
        for (var i = 1; i <= steps; i++)
        {
            var part = i / (float) steps;
            rows.Add((tall * part, (forward * (Out * MathF.Sqrt(part))) - (Vector3.UnitZ * ((Drop * part) - 0.03f))));
        }

        // its foot runs out over the water
        rows.Add((tall + (falls.Foot / 2), rows[^1].Item2 + (forward * (falls.Foot / 2 / flat))));
        return rows;
    }

    // what its size is on a flat canvas
    internal Vector2 Size => new(Vector3.Distance(Left, Right) * PixelsPerTile, (Drop * PixelsPerTile * Upright) + (falls.Foot / 2));

    // the water below heaves, and the mist stands over its foot
    internal SceneCard? Update(double seconds, SceneCamera camera)
    {
        var strength = Math.Clamp(falls.Strength, 0, 1);
        Into?.Chop(this, Foot, Vector3.Distance(Left, Right), IsShown ? strength : 0);
        var mist = falls.Mist;
        
        // the mist rises all along it, whichever way it's seen from
        var along = Right - Left;
        along = along.LengthSquared() > 0 ? Vector3.Normalize(along) : camera.Right;
        var across = MathF.Max(MathF.Abs(Vector3.Dot(along, camera.Right)), 0.4f);
        mist.SourceWidth = Size.X * across * MathF.Max(falls.MistSpread, 0);
        mist.Age = (float) (seconds % 100000.0);
        mist.Opacity = strength;
        var (wide, tall) = ((mist.SourceWidth / 2) + mist.Radius + MathF.Abs(mist.Drift) + mist.PuffSize, (mist.Radius * mist.Squash) + mist.PuffSize);
        _mist ??= new SceneCard(mist, default) { IsOnGround = true, Softness = 0.3f };
        (_mist.Area, _mist.PixelsPerTile, _mist.Nearer) = (new Rect(-wide, -tall - (mist.Rise * 1.4f), wide * 2, (tall * 2) + (mist.Rise * 1.4f)), PixelsPerTile, 0.3f);
        _mist.Along = along / (Vector3.Dot(along, camera.Right) < 0 ? -across : across);
        _mist.At = Foot + (Forward * (falls.MistOffsetY / PixelsPerTile));
        return IsShown && HasMist && strength > 0 ? _mist : null;
    }
}
