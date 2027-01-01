using System.Numerics;
using System.Runtime.InteropServices;

namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// The shape of a stretch of land seen from straight above: a grid of heights, for a <see cref="TerrainView"/>. (A
/// SceneHeights is different: the height under every pixel of a picture that was drawn at a slant.)
///
/// The land is measured in map pixels: x runs east from the west edge, z runs south from the north edge and y is up.
/// Samples are <see cref="ColumnSpacing"/> apart going east and <see cref="RowSpacing"/> apart going south, and one unit
/// of height (a game's level) stands <see cref="UnitHeight"/> tall.
///
/// A map drawn by a camera tilted down by an angle squashes the ground it shows, and <see cref="FromTiltedMap"/> undoes
/// that so the land has its true proportions.
/// </summary>
public sealed class TerrainHeights
{
    #region Constants

    // map pixels behind something before a sample counts as hidden
    private const float HiddenSlack = 0.5f;

    #endregion

    #region Fields

    private readonly float[] _values;

    #endregion

    #region Structures

    // where hidden ground takes its picture from, and how hidden it is, 0 or 1
    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Borrowed(float Place, float Hidden);

    #endregion

    #region Constructors

    // values a row at a time from the north west corner, in units of height, NaN where there's no land
    public TerrainHeights(int columns, int rows, float[] values, float columnSpacing = 1, float rowSpacing = 1, float unitHeight = 1)
    {
        if (columns < 2 || rows < 2 || values.Length != (long) columns * rows) throw new ArgumentException("The heights must be columns x rows numbers, at least 2 each way.");
        if (!(columnSpacing > 0) || !(rowSpacing > 0) || !(unitHeight > 0)) throw new ArgumentException("The spacings and the unit height must be more than 0.");

        Columns = columns;
        Rows = rows;
        ColumnSpacing = columnSpacing;
        RowSpacing = rowSpacing;
        UnitHeight = unitHeight;
        _values = values;

        var (min, max) = (float.MaxValue, float.MinValue);
        foreach (var value in values)
        {
            if (float.IsNaN(value))
            {
                HasHoles = true;
                continue;
            }

            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        (Min, Max) = min <= max ? (min, max) : (0, 0);
    }

    #endregion

    #region Properties

    public int Columns { get; }

    public int Rows { get; }

    public float ColumnSpacing { get; }

    public float RowSpacing { get; }

    public float UnitHeight { get; }

    // the lowest and highest heights there are, in units of height
    public float Min { get; }

    public float Max { get; }

    // some of it has no land
    internal bool HasHoles { get; }

    // how much longer a step south is on the ground than on the map, 1 for a map seen from straight above
    internal float Stretch => RowSpacing / ColumnSpacing;

    // how far up a map drawn at a slant (in map pixels down the land) a map pixel of height shows
    internal float Lift => MathF.Sqrt(Math.Max(0, 1 - (1 / (Stretch * Stretch)))) * Stretch;

    // how far down the camera that draws the map looks, in degrees
    internal float CameraAngle => Math.Clamp(float.RadiansToDegrees(MathF.Asin(Math.Min(1, 1 / Stretch))), 1, 89);

    // how far the land goes east and south
    public float Width => (Columns - 1) * ColumnSpacing;

    public float Depth => (Rows - 1) * RowSpacing;

    #endregion

    #region Methods

    /// <summary>
    /// The land of a map drawn by a camera tilted down <paramref name="cameraAngle"/> degrees from level (90 is straight
    /// down): a height for every <paramref name="step"/> map pixels both ways, where one unit of height lifts a surface
    /// <paramref name="rowsPerUnit"/> pixels up the map. The heights are by place on the ground, not by place on the
    /// picture.
    /// </summary>
    public static TerrainHeights FromTiltedMap(int columns, int rows, float[] values, float step, float cameraAngle, float rowsPerUnit)
    {
        if (cameraAngle is not (> 0 and < 90)) throw new ArgumentException("The camera angle must be between 0 and 90 degrees.");

        var angle = float.DegreesToRadians(cameraAngle);
        return new TerrainHeights(columns, rows, values, step, step / MathF.Sin(angle), rowsPerUnit / MathF.Cos(angle));
    }

    // the height of one sample, in units of height, NaN where there's no land or outside it
    public float this[int column, int row] =>
        column < 0 || row < 0 || column >= Columns || row >= Rows ? float.NaN : _values[(row * Columns) + column];

    // how high the ground stands at a place, in map pixels like x and z, NaN where there's no land or outside it
    public float GroundAt(float x, float z)
    {
        if (!(x >= 0 && z >= 0 && x <= Width && z <= Depth)) return float.NaN;

        var column = Math.Min((int) (x / ColumnSpacing), Columns - 2);
        var row = Math.Min((int) (z / RowSpacing), Rows - 2);
        var across = (x / ColumnSpacing) - column;
        var down = (z / RowSpacing) - row;
        return UnitHeight * float.Lerp(
            float.Lerp(this[column, row], this[column + 1, row], across),
            float.Lerp(this[column, row + 1], this[column + 1, row + 1], across), down);
    }

    // where a line first meets the ground, null when it never does
    internal Vector3? Hit(Vector3 from, Vector3 to)
    {
        // only the stretch of it inside the box round the land
        var (start, end) = (0f, 1f);
        var way = to - from;
        if (!Clip(from.X, way.X, 0, Width) || !Clip(from.Z, way.Z, 0, Depth) || !Clip(from.Y, way.Y, (Min * UnitHeight) - 1, (Max * UnitHeight) + 1)) return null;

        var length = way.Length() * (end - start);
        var steps = Math.Clamp((int) (length / (Math.Min(ColumnSpacing, RowSpacing) / 2)), 1, 50000);
        var above = start;
        for (var i = 0; i <= steps; i++)
        {
            var at = start + ((end - start) * i / steps);
            if (!IsUnder(at))
            {
                above = at;
                continue;
            }

            // the ground is between the last two spots
            for (var k = 0; k < 12; k++)
            {
                var middle = (above + at) / 2;
                if (IsUnder(middle)) at = middle;
                else above = middle;
            }

            return from + (way * at);
        }

        return null;

        bool IsUnder(float at)
        {
            var spot = from + (way * at);
            return spot.Y <= GroundAt(Math.Clamp(spot.X, 0, Width), Math.Clamp(spot.Z, 0, Depth));
        }

        bool Clip(float at, float step, float low, float high)
        {
            if (Math.Abs(step) < 0.00001f) return at >= low && at <= high;

            var (first, last) = ((low - at) / step, (high - at) / step);
            start = Math.Max(start, Math.Min(first, last));
            end = Math.Min(end, Math.Max(first, last));
            return start <= end;
        }
    }

    // the same places have land, so the same triangles fit
    internal bool HasSameShape(TerrainHeights other)
    {
        if (Columns != other.Columns || Rows != other.Rows || HasHoles != other.HasHoles) return false;
        if (!HasHoles) return true;

        for (var i = 0; i < _values.Length; i++)
        {
            if (float.IsNaN(_values[i]) != float.IsNaN(other._values[i])) return false;
        }

        return true;
    }

    // which way the ground faces at one sample
    internal Vector3 NormalAt(int column, int row)
    {
        var here = this[column, row];
        var west = Or(this[column - 1, row], here);
        var east = Or(this[column + 1, row], here);
        var north = Or(this[column, row - 1], here);
        var south = Or(this[column, row + 1], here);

        // at an edge only one side has ground, one sample away instead of two
        var across = (column > 0 && column < Columns - 1 ? 2 : 1) * ColumnSpacing;
        var down = (row > 0 && row < Rows - 1 ? 2 : 1) * RowSpacing;
        return Vector3.Normalize(new Vector3((west - east) * UnitHeight / across, 1, (north - south) * UnitHeight / down));
    }

    // ground behind something higher isn't on a map drawn at a slant: its own place on the picture shows what's in front of it.
    // For every sample, whether it's hidden like that (1) or not (0), and where on the picture (in map pixels down the land) to
    // find ground that suits it: the ground that shows again further north, mirrored
    internal Borrowed[] Borrow()
    {
        var samples = new Borrowed[_values.Length];
        var up = UnitHeight * Lift;
        Parallel.For(0, Columns, column =>
        {
            // northward from the south edge. What's lower on the picture than something passed is behind it
            var top = float.MaxValue;
            var start = -1;
            for (var row = Rows - 1; row >= 0; row--)
            {
                var place = Place(column, row);
                if (float.IsNaN(place)) continue;

                samples[(row * Columns) + column] = new Borrowed(Math.Max(0, place), 0);
                if (place > top + HiddenSlack)
                {
                    if (start < 0) start = row;
                    continue;
                }

                // what's in front can end anywhere between two samples, so the mirror stands one further on when that shows too
                if (start >= 0)
                {
                    if (row > 0 && Place(column, row - 1) is var next && next <= place)
                    {
                        place = next;
                        row--;
                    }

                    Hide(row, start, place);
                    samples[(row * Columns) + column] = new Borrowed(Math.Max(0, place), 1);
                }

                start = -1;
                top = Math.Min(top, place);
            }

            // hidden all the way to the north edge
            if (start >= 0) Hide(-1, start, top);
            return;

            // the samples between the ground that shows again and the edge in front, and that edge itself: it isn't hidden, but
            // the hidden ground next to it is blended from there
            void Hide(int shows, int last, float mirror)
            {
                for (var row = shows + 1; row <= Math.Min(last + 1, Rows - 1); row++)
                {
                    if (float.IsNaN(this[column, row])) continue;

                    samples[(row * Columns) + column] = new Borrowed(Math.Max(0, mirror - ((row - shows) * RowSpacing)), row <= last ? 1 : 0);
                }
            }
        });

        // the ground beside it is blended the same way
        var beside = (Borrowed[]) samples.Clone();
        Parallel.For(0, Rows, row =>
        {
            for (var column = 0; column < Columns; column++)
            {
                var i = (row * Columns) + column;
                if (samples[i].Hidden > 0 || float.IsNaN(_values[i])) continue;

                if (column > 0 && samples[i - 1].Hidden > 0) beside[i] = samples[i - 1] with { Hidden = 0 };
                else if (column < Columns - 1 && samples[i + 1].Hidden > 0) beside[i] = samples[i + 1] with { Hidden = 0 };
            }
        });
        return beside;

        float Place(int column, int row) => (row * RowSpacing) - (_values[(row * Columns) + column] * up);
    }

    private static float Or(float value, float other) => float.IsNaN(value) ? other : value;

    #endregion
}
