using Windows.Graphics.Imaging;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// How high the surface is under every pixel of a pre-rendered picture (a map, a room), in a game's units of height
/// (its levels). A <see cref="Water"/> fills it (<see cref="Water.Heights"/>): wherever a region's level is above it
/// there's water, so raising the level climbs the real banks and lowering it pulls back down the real slopes. A
/// <see cref="SceneDepth"/> uses it to hide pictures behind whatever stands nearer the camera, pixel by pixel.
///
/// A file of them is a PNG the same size as the picture it goes with, lined up pixel for pixel, holding a 16-bit height
/// for every pixel split across two channels (high byte red, low byte green), because some image loaders quietly cut a
/// 16-bit grey PNG down to 8 bits: R * 256 + G is the height, with <see cref="Zero"/> at height 0 and
/// <see cref="StepsPerUnit"/> steps to one unit (about -16 to 16 units, to a two-thousandth of one). Blue is 255
/// where there is a height and 0 where there isn't; a pixel with none has no height and the water there uses its
/// region's own floor, as it does without heights at all.
/// </summary>
public sealed class SceneHeights
{
    #region Constants

    // R * 256 + G for height 0
    public const int Zero = 32768;

    // R * 256 + G steps to one unit of height
    public const float StepsPerUnit = 2048.0f;

    #endregion

    #region Fields

    private readonly float[] _values;

    #endregion

    #region Constructors

    // heights from numbers, a row at a time from the top left, NaN where there is none
    public SceneHeights(int width, int height, float[] values)
    {
        if (width <= 0 || height <= 0 || values.Length != width * height) throw new ArgumentException("The heights must be width x height numbers.");

        Width = width;
        Height = height;
        _values = values;
        var min = float.MaxValue;
        var max = float.MinValue;
        foreach (var v in values)
        {
            if (float.IsNaN(v)) continue;
            min = Math.Min(min, v);
            max = Math.Max(max, v);
        }

        Min = min <= max ? min : 0;
        Max = min <= max ? max : 0;
    }

    #endregion

    #region Properties

    public int Width { get; }

    public int Height { get; }

    // the lowest and highest heights there are
    public float Min { get; }

    public float Max { get; }

    #endregion

    #region Methods

    // the height at a pixel, NaN where there's none or outside the picture
    public float this[int x, int y] => x < 0 || y < 0 || x >= Width || y >= Height ? float.NaN : _values[(y * Width) + x];

    // the height at a point in the picture's pixels, NaN where there's none
    public float At(float x, float y) => this[(int) MathF.Floor(x), (int) MathF.Floor(y)];

    /// <summary>
    /// Reads a heights file (see the class). A path that isn't rooted is from the app's folder, like a picture's. Null
    /// when there's no such file or it can't be read.
    /// </summary>
    public static async Task<SceneHeights?> LoadAsync(string path)
    {
        var fullPath = Path.IsPathRooted(path) ? path : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
        if (!File.Exists(fullPath)) return null;

        try
        {
            await using var file = File.OpenRead(fullPath);
            var decoder = await BitmapDecoder.CreateAsync(file.AsRandomAccessStream());

            // the numbers exactly as they are in the file: no colour management, no rotation
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight, new BitmapTransform(),
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            return FromRgba(data.DetachPixelData(), (int) decoder.PixelWidth, (int) decoder.PixelHeight);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException ||
                                          exception.HResult == unchecked((int) 0x88982F50))
        {
            return null;
        }
    }

    // heights from a file's pixels, four bytes each (red, green, blue, alpha)
    public static SceneHeights FromRgba(byte[] pixels, int width, int height)
    {
        var values = new float[width * height];
        for (var i = 0; i < values.Length; i++)
        {
            var p = i * 4;
            values[i] = pixels[p + 2] < 128 ? float.NaN : (((pixels[p] * 256) + pixels[p + 1]) - Zero) / StepsPerUnit;
        }

        return new SceneHeights(width, height, values);
    }

    #endregion
}
