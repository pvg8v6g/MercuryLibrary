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

    // up and to the left of the map, like the light in the painted art
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.5f, 1.0f, -0.35f));

    private static readonly byte[] White = [255, 255, 255, 255];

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

    private TerrainHeights? _heights;
    private IntPtr _vertices;
    private IntPtr _indices;
    private uint _indexCount;

    private TerrainImage? _ground;
    private IntPtr _groundView;

    private TerrainImage? _overlay;
    private IntPtr _overlayView;

    private TerrainImage? _detail;
    private IntPtr _detailView;

    private RockSurface? _rock;
    private IReadOnlyList<RockTexture> _rockKinds = [];
    private IntPtr _coverView;
    private IntPtr _sharesView;
    private IntPtr _rocksView;

    private CanvasRenderTarget? _picture;
    private IntPtr _color;
    private IntPtr _colorView;
    private IntPtr _depth;
    private IntPtr _depthView;

    #endregion

    #region Structures

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Vertex(Vector3 Position, Vector3 Normal, TerrainHeights.Borrowed Borrowed);

    // the shader's Constants
    [StructLayout(LayoutKind.Sequential)]
    private struct Constants
    {
        public Matrix4x4 ViewProjection;
        public Vector2 PictureScale;
        public float Shading;
        public float Lift;
        public Vector3 Sun;
        public float Overlaid;
        public Vector2 OverlayScale;
        public Vector2 BrushAt;
        public float BrushRadius;
        public float BrushStretch;
        public float RockKinds;
        public float PatchSize;
        public Vector4 DetailArea;
        public Vector2 RockOrigin;
        public float PixelsPerMetre;
        public float MetresPerHeight;
        public float TextureSize;
        public float PatchAmount;
        public int Seed;
        public float SeesBehind;
        public Vector4 Water;
    }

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
                EnsureLand(frame.Heights);
                EnsureGround(frame.Ground);
                EnsureOverlay(frame.Overlay);
                EnsureDetail(frame.Detail?.Picture);
                EnsureRock(frame.Rock);

                var size = _picture!.SizeInPixels;
                D3D11.SetTarget(_context, _colorView, _depthView, _rasterizer, size.Width, size.Height);
                D3D11.Clear(_context, _colorView, _depthView, frame.Sky);
                if (frame.Heights is { } heights && _indexCount > 0) DrawLand(heights, frame);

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
        var tileSize = frame.TileSize;
        var overLand = new Vector2(1 / heights.Width, 1 / heights.Depth);
        var constants = new Constants
        {
            ViewProjection = frame.ViewProjection,
            PictureScale = tileSize > 0 ? new Vector2(1 / tileSize) : overLand,
            Shading = frame.Shading,
            Lift = frame.Tilted ? heights.Lift : 0,
            Sun = Sun,
            Overlaid = frame.Overlay is null ? 0 : 1,
            OverlayScale = overLand,
            BrushAt = new Vector2(frame.Brush.X, frame.Brush.Y),
            BrushRadius = frame.Brush.Z,
            BrushStretch = 1 / heights.Stretch,
            SeesBehind = frame.SeesBehind ? 1 : 0
        };
        if (frame.Detail is { } detail && tileSize <= 0)
        {
            var (across, down) = (heights.Width, heights.Depth / heights.Stretch);
            constants.DetailArea = new Vector4(detail.X / across, detail.Y / down, across / detail.Width, down / detail.Height);
        }

        if (frame.Rock is { } rock)
        {
            constants.RockKinds = Math.Min(rock.Kinds.Count, RockSurface.MostKinds);
            constants.PatchSize = rock.PatchSize;
            constants.RockOrigin = new Vector2(rock.OriginX, rock.OriginY);
            constants.PixelsPerMetre = rock.PixelsPerMetre;
            constants.MetresPerHeight = rock.MetresPerUnit / heights.UnitHeight;
            constants.TextureSize = rock.TextureSize;
            constants.PatchAmount = rock.Kinds.Any(x => x.Patches is not null) ? rock.PatchAmount : 0;
            constants.Seed = rock.Seed;
            constants.Water = new Vector4(rock.WaterColor.R, rock.WaterColor.G, rock.WaterColor.B, rock.WaterColor.A) / 255;
        }

        D3D11.Update(_context, _constants, new ReadOnlySpan<Constants>(in constants));

        D3D11.SetShaders(_context, _layout, _vertexShader, _pixelShader, _constants);
        D3D11.SetTexture(_context, 0, _groundView, tileSize > 0 ? _wrap : _clamp);
        D3D11.SetTexture(_context, 1, _overlayView, _clamp);
        D3D11.SetTexture(_context, 2, _detailView, _clamp);
        D3D11.SetTexture(_context, 3, _coverView, _clamp);
        D3D11.SetTexture(_context, 4, _sharesView, _clamp);
        D3D11.SetTexture(_context, 5, _rocksView, _wrap);
        D3D11.SetTriangles(_context, _vertices, (uint) Marshal.SizeOf<Vertex>(), _indices);
        D3D11.DrawIndexed(_context, _indexCount);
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
        _constants = D3D11.CreateBuffer<Constants>(_device, [new Constants()], D3D11.BindConstants, D3D11.UsageDefault);
        _rasterizer = D3D11.CreateTwoSidedRasterizer(_device);
        _clamp = D3D11.CreateAnisotropicSampler(_device, D3D11.AddressClamp);
        _wrap = D3D11.CreateAnisotropicSampler(_device, D3D11.AddressWrap);
        _state = D3D11.CreateContextState(_device);
        _context = D3D11.GetImmediateContext(_device);
        _context1 = D3D11.GetContext1(_context);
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

    // the land as triangles, a corner to every sample
    private void EnsureLand(TerrainHeights? heights)
    {
        if (ReferenceEquals(heights, _heights)) return;

        // land reshaped while it's painted keeps its triangles
        if (heights is not null && _heights is not null && _indexCount > 0 && heights.HasSameShape(_heights))
        {
            D3D11.Release(ref _vertices);
            _vertices = D3D11.CreateBuffer<Vertex>(_device, Corners(heights), D3D11.BindVertices, D3D11.UsageImmutable);
            _heights = heights;
            return;
        }

        ReleaseLand();
        if (heights is not null)
        {
            var indices = Triangles(heights);
            if (indices.Length > 0)
            {
                _vertices = D3D11.CreateBuffer<Vertex>(_device, Corners(heights), D3D11.BindVertices, D3D11.UsageImmutable);
                _indices = D3D11.CreateBuffer<uint>(_device, indices, D3D11.BindIndices, D3D11.UsageImmutable);
                _indexCount = (uint) indices.Length;
            }
        }

        _heights = heights;
    }

    private static Vertex[] Corners(TerrainHeights heights)
    {
        var vertices = new Vertex[heights.Columns * heights.Rows];
        var borrowed = heights.Borrow();
        Parallel.For(0, heights.Rows, row =>
        {
            for (var column = 0; column < heights.Columns; column++)
            {
                var height = heights[column, row];
                if (float.IsNaN(height)) continue;

                var i = (row * heights.Columns) + column;
                vertices[i] = new Vertex(
                    new Vector3(column * heights.ColumnSpacing, height * heights.UnitHeight, row * heights.RowSpacing), heights.NormalAt(column, row), borrowed[i]);
            }
        });
        return vertices;
    }

    // two triangles between every four samples, none where one of them has no land
    private static uint[] Triangles(TerrainHeights heights)
    {
        var indices = new uint[(heights.Columns - 1) * (heights.Rows - 1) * 6];
        var count = 0;
        for (var row = 0; row < heights.Rows - 1; row++)
        {
            for (var column = 0; column < heights.Columns - 1; column++)
            {
                if (float.IsNaN(heights[column, row] + heights[column + 1, row] + heights[column, row + 1] + heights[column + 1, row + 1])) continue;

                var northWest = (uint) ((row * heights.Columns) + column);
                var southWest = northWest + (uint) heights.Columns;
                indices[count++] = northWest;
                indices[count++] = northWest + 1;
                indices[count++] = southWest;
                indices[count++] = southWest;
                indices[count++] = northWest + 1;
                indices[count++] = southWest + 1;
            }
        }

        return count == indices.Length ? indices : indices[..count];
    }

    private void EnsureGround(TerrainImage? ground)
    {
        if (_groundView != IntPtr.Zero && ReferenceEquals(ground, _ground)) return;

        D3D11.Release(ref _groundView);
        _groundView = CreatePicture(ground);
        _ground = ground;
    }

    private void EnsureOverlay(TerrainImage? overlay)
    {
        if (_overlayView != IntPtr.Zero && ReferenceEquals(overlay, _overlay)) return;

        D3D11.Release(ref _overlayView);
        _overlayView = CreatePicture(overlay);
        _overlay = overlay;
    }

    private void EnsureDetail(TerrainImage? detail)
    {
        if (_detailView != IntPtr.Zero && ReferenceEquals(detail, _detail)) return;

        D3D11.Release(ref _detailView);
        _detailView = CreatePicture(detail);
        _detail = detail;
    }

    // the textures stay while the land is painted: only where the rock is changes then
    private void EnsureRock(RockSurface? rock)
    {
        if (_rocksView != IntPtr.Zero && ReferenceEquals(rock, _rock)) return;

        D3D11.Release(ref _coverView);
        D3D11.Release(ref _sharesView);
        _coverView = CreatePicture(rock?.Cover);
        _sharesView = CreatePictures(rock?.Shares ?? [], D3D11.FormatRgba8);
        _rock = rock;

        var kinds = rock?.Kinds ?? _rockKinds;
        if (_rocksView != IntPtr.Zero && kinds.SequenceEqual(_rockKinds)) return;

        D3D11.Release(ref _rocksView);
        _rocksView = CreatePictures([.. kinds.Take(RockSurface.MostKinds).SelectMany(x => new[] { x.Texture, x.Patches ?? x.Texture })], D3D11.FormatRgba8Screen);
        _rockKinds = kinds;
    }

    // pictures kept as one array with their smaller copies, all brought to the size of the biggest. The shader only takes an
    // array, so there are always at least two
    private IntPtr CreatePictures(IReadOnlyList<TerrainImage> pictures, uint format)
    {
        var width = pictures.Select(x => x.Width).DefaultIfEmpty(1).Max();
        var height = pictures.Select(x => x.Height).DefaultIfEmpty(1).Max();
        var sizes = (uint) BitOperations.Log2((uint) Math.Max(width, height)) + 1;
        var texture = D3D11.CreateTexture(_device, new D3D11.TextureDesc
        {
            Width = (uint) width, Height = (uint) height, MipLevels = sizes, ArraySize = (uint) Math.Max(2, pictures.Count), SampleCount = 1, Format = format,
            BindFlags = D3D11.BindShaderResource | D3D11.BindRenderTarget, Misc = D3D11.MiscGenerateMips
        });
        try
        {
            var view = D3D11.CreateShaderResourceView(_device, texture);
            for (var i = 0; i < pictures.Count; i++) D3D11.Update<byte>(_context, texture, Sized(pictures[i], width, height), (uint) width * 4, (uint) i * sizes);
            D3D11.GenerateMips(_context, view);
            return view;
        }
        finally
        {
            D3D11.Release(ref texture);
        }
    }

    // a picture that repeats, stretched to a size
    private static byte[] Sized(TerrainImage picture, int width, int height)
    {
        if (picture.Width == width && picture.Height == height) return picture.Pixels;

        var pixels = new byte[width * height * 4];
        Parallel.For(0, height, y =>
        {
            var fromY = ((y + 0.5f) * picture.Height / height) - 0.5f + picture.Height;
            var (top, down) = ((int) fromY, fromY - (int) fromY);
            for (var x = 0; x < width; x++)
            {
                var fromX = ((x + 0.5f) * picture.Width / width) - 0.5f + picture.Width;
                var (left, right) = ((int) fromX, fromX - (int) fromX);
                for (var k = 0; k < 4; k++)
                {
                    pixels[(((y * width) + x) * 4) + k] = (byte) (float.Lerp(float.Lerp(At(left, top, k), At(left + 1, top, k), right),
                        float.Lerp(At(left, top + 1, k), At(left + 1, top + 1, k), right), down) + 0.5f);
                }
            }
        });
        return pixels;

        float At(int x, int y, int k) => picture.Pixels[(((y % picture.Height * picture.Width) + (x % picture.Width)) * 4) + k];
    }

    // a picture with its smaller copies, so far-off ground doesn't shimmer
    private IntPtr CreatePicture(TerrainImage? ground)
    {
        var width = (uint) (ground?.Width ?? 1);
        var height = (uint) (ground?.Height ?? 1);
        var texture = D3D11.CreateTexture(_device, new D3D11.TextureDesc
        {
            Width = width, Height = height, MipLevels = 0, ArraySize = 1, SampleCount = 1, Format = D3D11.FormatRgba8,
            BindFlags = D3D11.BindShaderResource | D3D11.BindRenderTarget, Misc = D3D11.MiscGenerateMips
        });
        try
        {
            // the view keeps the texture alive
            var view = D3D11.CreateShaderResourceView(_device, texture);
            D3D11.Update<byte>(_context, texture, ground?.Pixels ?? White, width * 4);
            D3D11.GenerateMips(_context, view);
            return view;
        }
        finally
        {
            D3D11.Release(ref texture);
        }
    }

    private static byte[] LoadShader(string name)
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

    private void ReleaseLand()
    {
        D3D11.Release(ref _vertices);
        D3D11.Release(ref _indices);
        _indexCount = 0;
        _heights = null;
    }

    private void ReleaseAll()
    {
        ReleasePicture();
        ReleaseLand();
        D3D11.Release(ref _groundView);
        _ground = null;
        D3D11.Release(ref _overlayView);
        _overlay = null;
        D3D11.Release(ref _detailView);
        _detail = null;
        D3D11.Release(ref _coverView);
        D3D11.Release(ref _sharesView);
        D3D11.Release(ref _rocksView);
        _rock = null;
        _rockKinds = [];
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
