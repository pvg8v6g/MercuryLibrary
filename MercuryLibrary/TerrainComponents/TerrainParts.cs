using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;

namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// One stretch of land on the graphics card: its triangles, the pictures on it and its rock. Everything is made again only
/// when it changes. The device and the context stay their owner's.
/// </summary>
internal sealed class TerrainParts(IntPtr device, IntPtr context) : IDisposable
{
    #region Constants

    // up and to the left of the map, like the light in the painted art
    private static readonly Vector3 Sun = Vector3.Normalize(new Vector3(-0.5f, 1.0f, -0.35f));

    private static readonly byte[] White = [255, 255, 255, 255];

    #endregion

    #region Fields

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

    #endregion

    #region Structures

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Vertex(Vector3 Position, Vector3 Normal, TerrainHeights.Borrowed Borrowed);

    // the shader's Constants
    [StructLayout(LayoutKind.Sequential)]
    internal struct Constants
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

    #region Properties

    public bool HasLand => _indexCount > 0;

    #endregion

    #region Drawing

    public void Ensure(TerrainHeights? heights, TerrainImage? ground, TerrainImage? overlay, TerrainImage? detail, RockSurface? rock)
    {
        EnsureLand(heights);
        EnsureGround(ground);
        EnsureOverlay(overlay);
        EnsureDetail(detail);
        EnsureRock(rock);
    }

    public static Constants ConstantsFor(TerrainHeights heights, TerrainFrame frame)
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

        return constants;
    }

    // with the shaders and constants set already. The ground's picture repeats, or is laid on once
    public void Draw(IntPtr clamp, IntPtr wrap, bool isRepeated)
    {
        D3D11.SetTexture(context, 0, _groundView, isRepeated ? wrap : clamp);
        D3D11.SetTexture(context, 1, _overlayView, clamp);
        D3D11.SetTexture(context, 2, _detailView, clamp);
        D3D11.SetTexture(context, 3, _coverView, clamp);
        D3D11.SetTexture(context, 4, _sharesView, clamp);
        D3D11.SetTexture(context, 5, _rocksView, wrap);
        DrawShape();
    }

    // its triangles without any pictures
    private void DrawShape()
    {
        D3D11.SetTriangles(context, _vertices, (uint) Marshal.SizeOf<Vertex>(), _indices);
        D3D11.DrawIndexed(context, _indexCount);
    }

    #endregion

    #region Resources

    // the land as triangles, a corner to every sample
    private void EnsureLand(TerrainHeights? heights)
    {
        if (ReferenceEquals(heights, _heights)) return;

        // land reshaped while it's painted keeps its triangles
        if (heights is not null && _heights is not null && _indexCount > 0 && heights.HasSameShape(_heights))
        {
            D3D11.Release(ref _vertices);
            _vertices = D3D11.CreateBuffer<Vertex>(device, Corners(heights), D3D11.BindVertices, D3D11.UsageImmutable);
            _heights = heights;
            return;
        }

        ReleaseLand();
        if (heights is not null)
        {
            var indices = Triangles(heights);
            if (indices.Length > 0)
            {
                _vertices = D3D11.CreateBuffer<Vertex>(device, Corners(heights), D3D11.BindVertices, D3D11.UsageImmutable);
                _indices = D3D11.CreateBuffer<uint>(device, indices, D3D11.BindIndices, D3D11.UsageImmutable);
                _indexCount = (uint) indices.Length;
            }
        }

        _heights = heights;
    }

    internal static Vertex[] Corners(TerrainHeights heights)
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
        _groundView = CreatePicture(device, context, ground);
        _ground = ground;
    }

    private void EnsureOverlay(TerrainImage? overlay)
    {
        if (_overlayView != IntPtr.Zero && ReferenceEquals(overlay, _overlay)) return;

        D3D11.Release(ref _overlayView);
        _overlayView = CreatePicture(device, context, overlay);
        _overlay = overlay;
    }

    private void EnsureDetail(TerrainImage? detail)
    {
        if (_detailView != IntPtr.Zero && ReferenceEquals(detail, _detail)) return;

        D3D11.Release(ref _detailView);
        _detailView = CreatePicture(device, context, detail);
        _detail = detail;
    }

    // the textures stay while the land is painted: only where the rock is changes then
    private void EnsureRock(RockSurface? rock)
    {
        if (_rocksView != IntPtr.Zero && ReferenceEquals(rock, _rock)) return;

        D3D11.Release(ref _coverView);
        D3D11.Release(ref _sharesView);
        _coverView = CreatePicture(device, context, rock?.Cover);
        _sharesView = CreatePictures(device, context, rock?.Shares ?? [], D3D11.FormatRgba8);
        _rock = rock;

        var kinds = rock?.Kinds ?? _rockKinds;
        if (_rocksView != IntPtr.Zero && kinds.SequenceEqual(_rockKinds)) return;

        D3D11.Release(ref _rocksView);
        _rocksView = CreatePictures(device, context, [.. PicturesOf(kinds)], D3D11.FormatRgba8Screen);
        _rockKinds = kinds;
    }

    // two for every kind, as the shader wants them
    public static IEnumerable<TerrainImage> PicturesOf(IReadOnlyList<RockTexture> kinds) => kinds.Take(RockSurface.MostKinds).SelectMany(x => new[] { x.Texture, x.Patches ?? x.Texture });

    // pictures kept as one array with their smaller copies, all brought to the size of the biggest. The shader only takes an
    // array, so there are always at least two
    public static IntPtr CreatePictures(IntPtr device, IntPtr context, IReadOnlyList<TerrainImage> pictures, uint format)
    {
        var width = pictures.Select(x => x.Width).DefaultIfEmpty(1).Max();
        var height = pictures.Select(x => x.Height).DefaultIfEmpty(1).Max();
        var sizes = (uint) BitOperations.Log2((uint) Math.Max(width, height)) + 1;
        var texture = D3D11.CreateTexture(device, new D3D11.TextureDesc
        {
            Width = (uint) width, Height = (uint) height, MipLevels = sizes, ArraySize = (uint) Math.Max(2, pictures.Count), SampleCount = 1, Format = format,
            BindFlags = D3D11.BindShaderResource | D3D11.BindRenderTarget, Misc = D3D11.MiscGenerateMips
        });
        try
        {
            var view = D3D11.CreateShaderResourceView(device, texture);
            for (var i = 0; i < pictures.Count; i++) D3D11.Update<byte>(context, texture, Sized(pictures[i], width, height), (uint) width * 4, (uint) i * sizes);
            D3D11.GenerateMips(context, view);
            return view;
        }
        finally
        {
            D3D11.Release(ref texture);
        }
    }

    // a picture that repeats, stretched to a size
    public static byte[] Sized(TerrainImage picture, int width, int height)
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
    public static IntPtr CreatePicture(IntPtr device, IntPtr context, TerrainImage? ground, uint format = D3D11.FormatRgba8)
    {
        var width = (uint) (ground?.Width ?? 1);
        var height = (uint) (ground?.Height ?? 1);
        var texture = D3D11.CreateTexture(device, new D3D11.TextureDesc
        {
            Width = width, Height = height, MipLevels = 0, ArraySize = 1, SampleCount = 1, Format = format,
            BindFlags = D3D11.BindShaderResource | D3D11.BindRenderTarget, Misc = D3D11.MiscGenerateMips
        });
        try
        {
            // the view keeps the texture alive
            var view = D3D11.CreateShaderResourceView(device, texture);
            D3D11.Update<byte>(context, texture, ground?.Pixels ?? White, width * 4);
            D3D11.GenerateMips(context, view);
            return view;
        }
        finally
        {
            D3D11.Release(ref texture);
        }
    }

    private void ReleaseLand()
    {
        D3D11.Release(ref _vertices);
        D3D11.Release(ref _indices);
        _indexCount = 0;
        _heights = null;
    }

    public void Dispose()
    {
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
    }

    #endregion
}
