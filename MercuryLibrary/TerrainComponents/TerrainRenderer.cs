using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;
using Microsoft.Graphics.Canvas;

namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// Draws a <see cref="TerrainView"/>'s land with Direct3D 11 on Win2D's own device, onto a picture Win2D then shows.
/// </summary>
internal sealed class TerrainRenderer : IDisposable
{
    #region Constants

    // every Direct3D 11 device can smooth edges with this many samples
    private const uint Samples = 4;

    #endregion

    #region Fields

    private CanvasDevice? _canvasDevice;
    private IntPtr _device;
    private IntPtr _context;
    private IntPtr _context1;
    private IntPtr _state;

    private IntPtr _vertexShader;
    private IntPtr _pixelShader;
    private IntPtr _layout;
    private IntPtr _constants;
    private IntPtr _rasterizer;
    private IntPtr _clamp;
    private IntPtr _wrap;

    private TerrainParts? _parts;

    private CanvasRenderTarget? _picture;
    private IntPtr _color;
    private IntPtr _colorView;
    private IntPtr _depth;
    private IntPtr _depthView;

    #endregion

    #region Drawing

    /// <summary>
    /// Draws the land and returns the picture of it, which is this renderer's own and good until the next draw. No ground
    /// picture draws it white. A tile size of 0 lays one copy of the ground picture over the whole of the land.
    /// </summary>
    public CanvasRenderTarget Draw(CanvasDevice device, TerrainFrame frame)
    {
        using (device.Lock())
        {
            EnsureDevice(device);
            EnsurePicture(device, frame.Width, frame.Height, frame.Dpi);

            // from here on the state is our own, so nothing Win2D set is changed
            var previous = D3D11.SwapState(_context1, _state);
            try
            {
                _parts!.Ensure(frame.Heights, frame.Ground, frame.Overlay, frame.Detail?.Picture, frame.Rock);

                var size = _picture!.SizeInPixels;
                D3D11.SetTarget(_context, _colorView, _depthView, _rasterizer, size.Width, size.Height);
                D3D11.Clear(_context, _colorView, _depthView, frame.Sky);
                if (frame.Heights is { } heights && _parts.HasLand) DrawLand(heights, frame);

                Resolve();
            }
            finally
            {
                var ours = D3D11.SwapState(_context1, previous);
                D3D11.Release(ref ours);
                D3D11.Release(ref previous);
            }
        }

        return _picture;
    }

    private void DrawLand(TerrainHeights heights, TerrainFrame frame)
    {
        D3D11.Update(_context, _constants, [TerrainParts.ConstantsFor(heights, frame)]);
        D3D11.SetShaders(_context, _layout, _vertexShader, _pixelShader, _constants);
        _parts!.Draw(_clamp, _wrap, frame.TileSize > 0);
    }

    // the smoothed picture onto the one Win2D shows
    private void Resolve()
    {
        var texture = Direct3DInterop.GetDxgiInterface(_picture!, Direct3DInterop.Texture2D);
        if (texture == IntPtr.Zero) throw new InvalidOperationException("The view's picture has no Direct3D texture.");

        D3D11.Resolve(_context, texture, _color, D3D11.FormatBgra8);
        D3D11.Release(ref texture);
    }

    #endregion

    #region Resources

    // everything made for one device, again if it was lost and remade
    private void EnsureDevice(CanvasDevice device)
    {
        if (_context1 != IntPtr.Zero && ReferenceEquals(device, _canvasDevice)) return;

        ReleaseAll();
        _canvasDevice = device;
        _device = Direct3DInterop.GetDxgiInterface(device, Direct3DInterop.Device1);
        if (_device == IntPtr.Zero) throw new InvalidOperationException("The 3D view needs Direct3D 11.1.");

        var vertexCode = LoadShader("TerrainVertex");
        _vertexShader = D3D11.CreateVertexShader(_device, vertexCode);
        _layout = D3D11.CreateLandLayout(_device, vertexCode);
        _pixelShader = D3D11.CreatePixelShader(_device, LoadShader("TerrainPixel"));
        _constants = D3D11.CreateBuffer<TerrainParts.Constants>(_device, [new TerrainParts.Constants()], D3D11.BindConstants, D3D11.UsageDefault);
        _rasterizer = D3D11.CreateTwoSidedRasterizer(_device);
        _clamp = D3D11.CreateAnisotropicSampler(_device, D3D11.AddressClamp);
        _wrap = D3D11.CreateAnisotropicSampler(_device, D3D11.AddressWrap);
        _state = D3D11.CreateContextState(_device);
        _context = D3D11.GetImmediateContext(_device);
        _context1 = D3D11.GetContext1(_context);
        _parts = new TerrainParts(_device, _context);
    }

    // what it draws on, the size of the view
    private void EnsurePicture(CanvasDevice device, float width, float height, float dpi)
    {
        if (_picture is not null && _depthView != IntPtr.Zero && _picture.Dpi.Equals(dpi) &&
            _picture.Size.Width.Equals(width) && _picture.Size.Height.Equals(height)) return;

        ReleasePicture();
        _picture = new CanvasRenderTarget(device, width, height, dpi);

        var size = _picture.SizeInPixels;
        var desc = new D3D11.TextureDesc
        {
            Width = size.Width, Height = size.Height, MipLevels = 1, ArraySize = 1, SampleCount = Samples,
            Format = D3D11.FormatBgra8, BindFlags = D3D11.BindRenderTarget
        };
        _color = D3D11.CreateTexture(_device, desc);
        _colorView = D3D11.CreateRenderTargetView(_device, _color);
        _depth = D3D11.CreateTexture(_device, desc with { Format = D3D11.FormatDepth32, BindFlags = D3D11.BindDepth });
        _depthView = D3D11.CreateDepthView(_device, _depth);
    }

    internal static byte[] LoadShader(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"MercuryLibrary.Shaders.{name}.bin")
                           ?? throw new InvalidOperationException($"The {name} shader is missing from the library.");
        var code = new byte[stream.Length];
        stream.ReadExactly(code);
        return code;
    }

    private void ReleasePicture()
    {
        D3D11.Release(ref _depthView);
        D3D11.Release(ref _depth);
        D3D11.Release(ref _colorView);
        D3D11.Release(ref _color);
        _picture?.Dispose();
        _picture = null;
    }

    private void ReleaseAll()
    {
        ReleasePicture();
        _parts?.Dispose();
        _parts = null;
        D3D11.Release(ref _wrap);
        D3D11.Release(ref _clamp);
        D3D11.Release(ref _rasterizer);
        D3D11.Release(ref _constants);
        D3D11.Release(ref _layout);
        D3D11.Release(ref _pixelShader);
        D3D11.Release(ref _vertexShader);
        D3D11.Release(ref _state);
        D3D11.Release(ref _context1);
        D3D11.Release(ref _context);
        D3D11.Release(ref _device);
        _canvasDevice = null;
    }

    // the view can be drawn again afterwards: everything is made afresh
    public void Dispose()
    {
        if (_canvasDevice is null) return;

        using (_canvasDevice.Lock())
        {
            ReleaseAll();
        }
    }

    #endregion
}
