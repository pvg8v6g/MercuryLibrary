using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas;
using Windows.Graphics.DirectX;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Who is in front, pixel by pixel, for pre-rendered map art. Everything is compared by where it stands on the ground:
/// the map row (map pixels, down the screen) of the spot on the ground directly under it. Whichever is lower on the map
/// is nearer the camera and in front.
///
/// Put it in the canvas' Sprites after the map art it describes and before the pictures it should hide. Give it the
/// art's heights (<see cref="SceneHeights"/>, lined up with the art) and how many map rows one unit of height lifts a
/// surface up the screen (<see cref="RowsPerUnit"/>): a pixel at row y showing a surface h high stands on the ground at
/// row y + h * RowsPerUnit. That's exact for art rendered with an orthographic camera.
///
/// Every picture after it with a <see cref="PictureBox.GroundRow"/> is then hidden wherever the map art in front of it
/// stands nearer the camera than its own ground row (ties go to the picture): a character walks behind a cliff, under
/// an arch, behind a wall, with no hand-cut layer over them. A picture with no ground row is drawn as it always was.
///
/// X and Y are the art's top left corner on the canvas, ScaleX and ScaleY how big a map pixel is on the canvas, the same
/// as the art's (with the art's scale, place both by their top left corner). Ground rows are in map pixels from the
/// art's top.
///
/// For art of several maps side by side, put in one for each, all before the pictures. They don't overlap, and every
/// picture's ground row is then counted from the top of the first one's art, whichever art it stands on.
/// </summary>
public class SceneDepth : PictureBox
{
    #region Fields

    private readonly Lock _lock = new();
    private CanvasBitmap? _rows;
    private CanvasDevice? _device;

    #endregion

    #region Properties

    public SceneHeights? Heights
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            lock (_lock) Forget();
        }
    }

    // map rows one unit of height lifts a surface up the screen
    public float RowsPerUnit
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            lock (_lock) Forget();
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// The map row the ground under a point of the art stands at (map pixels from the art's top): its row plus its
    /// height lifted by RowsPerUnit. Its own row where the art has no height there.
    /// </summary>
    public float GroundRowAt(float x, float y)
    {
        var h = Heights?.At(x, y) ?? float.NaN;
        return float.IsNaN(h) ? y : y + (h * RowsPerUnit);
    }

    // every pixel's ground row as a picture (red, full float precision), made again when the heights change. Pixels with
    // no height never hide anything
    internal CanvasBitmap? RowsBitmap(CanvasDevice device)
    {
        lock (_lock)
        {
            if (Heights is not { } heights) return null;
            if (_rows is not null && ReferenceEquals(_device, device)) return _rows;

            var values = new float[heights.Width * heights.Height * 4];
            for (var y = 0; y < heights.Height; y++)
            {
                for (var x = 0; x < heights.Width; x++)
                {
                    var h = heights[x, y];
                    var i = ((y * heights.Width) + x) * 4;
                    values[i] = float.IsNaN(h) ? Never : y + (h * RowsPerUnit);
                    values[i + 3] = 1.0f;
                }
            }

            _rows?.Dispose();
            var pixels = MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
            _rows = CanvasBitmap.CreateFromBytes(device, pixels, heights.Width, heights.Height, DirectXPixelFormat.R32G32B32A32Float, 96,
                CanvasAlphaMode.Premultiplied);
            _device = device;
            return _rows;
        }
    }

    // a ground row so far back it never hides anything
    internal const float Never = -1.0e9f;

    private void Forget()
    {
        _rows?.Dispose();
        _rows = null;
    }

    #endregion
}
