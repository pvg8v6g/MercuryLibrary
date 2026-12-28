using Windows.Graphics.Imaging;

namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// The picture laid over the land of a <see cref="TerrainView"/>: read from a file, or made from pixels in memory (four
/// bytes each: red, green, blue, alpha, a row at a time from the top left). Its transparency is ignored. The view
/// notices a new TerrainImage, not a change to the pixels of the one it has.
/// </summary>
public sealed class TerrainImage
{
    #region Constants

    // the biggest picture Direct3D 11 takes
    public const int MaxSize = 16384;

    #endregion

    #region Constructors

    public TerrainImage(int width, int height, byte[] pixels)
    {
        if (width is <= 0 or > MaxSize || height is <= 0 or > MaxSize) throw new ArgumentException($"The picture must be 1 to {MaxSize} pixels each way.");
        if (pixels.Length != width * height * 4) throw new ArgumentException("The pixels must be width x height x 4 bytes.");

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    #endregion

    #region Properties

    public int Width { get; }

    public int Height { get; }

    public byte[] Pixels { get; }

    #endregion

    #region Methods

    /// <summary>
    /// Reads a picture. A path that isn't rooted is from the app's folder. Null when there's no such file, it can't be
    /// read or it's too big.
    /// </summary>
    public static async Task<TerrainImage?> LoadAsync(string path)
    {
        var fullPath = Path.IsPathRooted(path) ? path : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path);
        if (!File.Exists(fullPath)) return null;

        try
        {
            await using var file = File.OpenRead(fullPath);
            var decoder = await BitmapDecoder.CreateAsync(file.AsRandomAccessStream());
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight, new BitmapTransform(),
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            return new TerrainImage((int) decoder.PixelWidth, (int) decoder.PixelHeight, data.DetachPixelData());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException ||
                                          exception.HResult == unchecked((int) 0x88982F50))
        {
            return null;
        }
    }

    #endregion
}
