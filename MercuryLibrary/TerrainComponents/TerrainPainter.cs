using System.Diagnostics;
using System.Numerics;
using Microsoft.Graphics.Canvas;

namespace MercuryLibrary.TerrainComponents;

// one picture to draw: its size in the page's units, its sharpness, and what's in it. The brush is where it is on the land
// (x and z) and its radius, 0 for none
internal sealed record TerrainFrame(float Width, float Height, float Dpi, TerrainHeights? Heights, TerrainImage? Ground,
    float TileSize, float Shading, Vector4 Sky, Matrix4x4 ViewProjection, TerrainImage? Overlay, Vector3 Brush, bool Tilted, RockSurface? Rock, GroundDetail? Detail, bool SeesBehind);

/// <summary>
/// Draws a <see cref="TerrainView"/> for as long as it's shown, on a thread of its own that owns everything it draws
/// with. The page never waits for it and does nothing for each frame. The thread sleeps until it's woken.
/// </summary>
/// <param name="move">Moves the camera on by some seconds. True while it still has some way to go.</param>
/// <param name="next">What to draw now, or null for nothing.</param>
/// <param name="show">Handed each new swap chain, on the drawing thread.</param>
internal sealed class TerrainPainter(Func<float, bool> move, Func<TerrainFrame?> next, Action<TerrainPainter, CanvasSwapChain> show)
{
    #region Constants

    // a stall (a breakpoint, a busy computer) isn't walked through in one go
    private const float LongestFrame = 0.1f;

    // the first step after a sleep
    private const float UsualFrame = 1 / 60f;

    #endregion

    #region Fields

    private readonly AutoResetEvent _wake = new(true);
    private readonly TerrainRenderer _renderer = new();
    private CanvasSwapChain? _swapChain;
    private volatile bool _stopped;

    #endregion

    #region Methods

    public void Start() => new Thread(Run) { IsBackground = true, Name = "Terrain View" }.Start();

    public void Wake() => _wake.Set();

    // the thread gives back what it holds as it ends. Nothing waits for it
    public void Stop()
    {
        _stopped = true;
        _wake.Set();
    }

    private void Run()
    {
        var moving = false;
        var last = 0L;
        while (true)
        {
            if (!moving) _wake.WaitOne();
            if (_stopped) break;

            var seconds = moving ? Math.Min(LongestFrame, (float) Stopwatch.GetElapsedTime(last).TotalSeconds) : UsualFrame;
            last = Stopwatch.GetTimestamp();
            moving = move(seconds);
            if (next() is { } frame) Draw(frame);
            else moving = false;
        }

        ReleaseAll();
    }

    private void Draw(TerrainFrame frame)
    {
        var device = CanvasDevice.GetSharedDevice();
        try
        {
            EnsureSwapChain(device, frame);
            var picture = _renderer.Draw(device, frame);
            using (var session = _swapChain!.CreateDrawingSession(default))
            {
                session.DrawImage(picture);
            }

            // waits for the screen, which paces a walk
            _swapChain.Present(1);
        }
        catch (Exception exception) when (device.IsDeviceLost(exception.HResult))
        {
            // the graphics device went (a driver update, say): everything is made again on the next one
            ReleaseAll();
            device.RaiseDeviceLost();
            _wake.Set();
        }
    }

    private void EnsureSwapChain(CanvasDevice device, TerrainFrame frame)
    {
        if (_swapChain is not null && ReferenceEquals(_swapChain.Device, device))
        {
            if (!_swapChain.Size.Width.Equals(frame.Width) || !_swapChain.Size.Height.Equals(frame.Height) || !_swapChain.Dpi.Equals(frame.Dpi))
            {
                _swapChain.ResizeBuffers(frame.Width, frame.Height, frame.Dpi);
            }

            return;
        }

        _swapChain?.Dispose();
        _swapChain = new CanvasSwapChain(device, frame.Width, frame.Height, frame.Dpi);
        show(this, _swapChain);
    }

    private void ReleaseAll()
    {
        _renderer.Dispose();
        _swapChain?.Dispose();
        _swapChain = null;
    }

    #endregion
}
