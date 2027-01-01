using System.Numerics;
using MercuryLibrary.Direct3D;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// The pictures of a scene on the graphics card. They're made on other threads, with their smaller copies, so that a part
/// of the world coming into view never holds up a frame: whoever asks early has them by the time they're seen.
/// </summary>
internal sealed class ScenePictures(IntPtr device)
{
    private sealed class Kept(Task<IntPtr> view)
    {
        public Task<IntPtr> View { get; } = view;

        public long Used { get; set; }
    }

    // pictures that belong together in one array are known by the list they're in
    private readonly Dictionary<(object Made, bool IsColour), Kept> _kept = [];

    // pictures that something else has come in place of
    private readonly HashSet<(object Made, bool IsColour)> _replaced = [];

    // what a byte of the screen's colours is as light, and back
    private static readonly float[] Light = [.. Enumerable.Range(0, 256).Select(x => x / 255f).Select(x => x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f))];
    private static readonly byte[] Screen = [.. Enumerable.Range(0, 16384).Select(x => x / 16383f).Select(x => (byte) (((x <= 0.0031308f ? x * 12.92f : (1.055f * MathF.Pow(x, 1 / 2.4f)) - 0.055f) * 255) + 0.5f))];

    public long Frame { get; set; }

    // how many are still being made
    public int Unfinished => _kept.Values.Count(x => !x.View.IsCompleted);

    /// <summary>The picture, made now if it has to be. Colours of things the sun shines on are mixed as light.</summary>
    public IntPtr Of(ModelPicture picture, bool isLight) => Ready(picture, isLight).GetAwaiter().GetResult();

    public IntPtr OfRocks(IReadOnlyList<RockTexture> kinds) => ReadyRocks(kinds).GetAwaiter().GetResult();

    public Task<IntPtr> Ready(TerrainImage picture, bool isLight) => Ready(picture, isLight, () => Make([picture], isLight, false));

    /// <summary>A model's picture, which is none when its file can't be read.</summary>
    public Task<IntPtr> Ready(ModelPicture picture, bool isLight) => Ready(picture, isLight, async () => await picture.ReadAsync().ConfigureAwait(false) is { } pixels ? Make([pixels], isLight, false) : IntPtr.Zero);

    public Task<IntPtr> ReadyRocks(IReadOnlyList<RockTexture> kinds) => Ready(kinds, true, () => Make([.. TerrainParts.PicturesOf(kinds)], true, true));

    // pictures in one array, their colours as they are on the screen
    public Task<IntPtr> ReadyAll(IReadOnlyList<TerrainImage> pictures) => Ready(pictures, false, () => Make(pictures, false, true));

    private Task<IntPtr> Ready(object made, bool isLight, Func<IntPtr> make) => Ready(made, isLight, () => Task.FromResult(make()));

    private Task<IntPtr> Ready(object made, bool isLight, Func<Task<IntPtr>> make)
    {
        if (!_kept.TryGetValue((made, isLight), out var kept)) _kept[(made, isLight)] = kept = new Kept(Task.Run(make));
        kept.Used = Frame;
        return kept.View;
    }

    private IntPtr Make(IReadOnlyList<TerrainImage> pictures, bool isLight, bool isArray)
    {
        var (width, height) = (pictures.Max(x => x.Width), pictures.Max(x => x.Height));
        var sizes = BitOperations.Log2((uint) Math.Max(width, height)) + 1;
        var levels = new List<(byte[] Pixels, uint RowPitch)>();
        foreach (var picture in pictures)
        {
            var (pixels, across, down) = (TerrainParts.Sized(picture, width, height), width, height);
            levels.Add((pixels, (uint) across * 4));
            for (var i = 1; i < sizes; i++)
            {
                var (smallerAcross, smallerDown) = (Math.Max(1, across / 2), Math.Max(1, down / 2));
                pixels = Smaller(pixels, across, down, smallerAcross, smallerDown, isLight);
                (across, down) = (smallerAcross, smallerDown);
                levels.Add((pixels, (uint) across * 4));
            }
        }

        // the shaders only take an array as one of at least two
        if (isArray && pictures.Count == 1) levels.AddRange([.. levels]);
        var texture = D3D11.CreateTexture(device, new D3D11.TextureDesc
        {
            Width = (uint) width, Height = (uint) height, MipLevels = (uint) sizes, ArraySize = (uint) (levels.Count / sizes), SampleCount = 1,
            Format = isLight ? D3D11.FormatRgba8Screen : D3D11.FormatRgba8, Usage = D3D11.UsageImmutable, BindFlags = D3D11.BindShaderResource
        }, levels);
        try
        {
            return D3D11.CreateShaderResourceView(device, texture);
        }
        finally
        {
            D3D11.Release(ref texture);
        }
    }

    // a picture at half its size, every pixel the middle of the ones it takes the place of
    private static byte[] Smaller(byte[] pixels, int width, int height, int across, int down, bool isLight)
    {
        var smaller = new byte[across * down * 4];
        Parallel.For(0, down, y =>
        {
            var (top, low) = Between(y, down, height);
            var (above, below) = (top * width, Math.Min(top + 1, height - 1) * width);
            for (var x = 0; x < across; x++)
            {
                var (left, right) = Between(x, across, width);
                var next = Math.Min(left + 1, width - 1);
                int a = (above + left) * 4, b = (above + next) * 4, c = (below + left) * 4, d = (below + next) * 4;
                for (var k = 0; k < 4; k++)
                {
                    var (p, q, r, s) = (pixels[a + k], pixels[b + k], pixels[c + k], pixels[d + k]);
                    smaller[(((y * across) + x) * 4) + k] = isLight && k < 3
                        ? Screen[(int) ((Mixed(Light[p], Light[q], Light[r], Light[s]) * 16383) + 0.5f)]
                        : (byte) (Mixed(p, q, r, s) + 0.5f);
                }

                float Mixed(float p, float q, float r, float s) => ((((p * (1 - right)) + (q * right)) * (1 - low)) + (((r * (1 - right)) + (s * right)) * low));
            }
        });
        return smaller;

        static (int First, float Next) Between(int i, int of, int from)
        {
            var at = Math.Max(0, ((i + 0.5f) * from / of) - 0.5f);
            return ((int) at, at - (int) at);
        }
    }

    /// <summary>Gives a picture back at the end of this frame, unless someone else shows it.</summary>
    public void Replaced(object made, bool isLight) => _replaced.Add((made, isLight));

    /// <summary>Gives back what was replaced. While land is painted there's a new picture every few frames.</summary>
    public void GiveBackReplaced()
    {
        if (_replaced.Count == 0) return;

        foreach (var key in _replaced.ToArray())
        {
            if (_kept.TryGetValue(key, out var kept) && kept.Used < Frame)
            {
                if (!kept.View.IsCompleted) continue;

                _kept.Remove(key);
                Release(kept);
            }

            if (kept is null || kept.Used < Frame) _replaced.Remove(key);
        }
    }

    /// <summary>Gives back what nobody has asked for in this many frames.</summary>
    public void GiveBack(long frames)
    {
        foreach (var (key, kept) in _kept.Where(x => Frame - x.Value.Used > frames && x.Value.View.IsCompleted).ToArray())
        {
            _kept.Remove(key);
            Release(kept);
        }
    }

    // the device has to outlive what's being made on it
    public void Clear()
    {
        foreach (var kept in _kept.Values) Release(kept);
        _kept.Clear();
        _replaced.Clear();
    }

    private static void Release(Kept kept)
    {
        try
        {
            var view = kept.View.GetAwaiter().GetResult();
            D3D11.Release(ref view);
        }
        catch (Exception)
        {
            // it was never made, and whoever asked for it has been told
        }
    }
}
