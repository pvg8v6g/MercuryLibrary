using System.Numerics;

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
    #region Fields

    private readonly float[] _values;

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

        var land = values.Where(x => !float.IsNaN(x)).DefaultIfEmpty(0);
        (Min, Max) = land.Aggregate((float.MaxValue, float.MinValue), (range, x) => (Math.Min(range.Item1, x), Math.Max(range.Item2, x)));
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

    private static float Or(float value, float other) => float.IsNaN(value) ? other : value;

    #endregion
}
