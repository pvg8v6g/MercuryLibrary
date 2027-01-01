using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;
using MercuryLibrary.ImageComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>A water's pictures and numbers on the graphics card, for Shaders\SceneWater.hlsl.</summary>
internal sealed class WaterParts(IntPtr device) : IDisposable
{
    #region Constants

    // the look's numbers in the order Water.hlsl declares them
    private static readonly string[] Names =
    [
        "BedTone", "BedHueStrength", "BedSaturation", "BedContrast", "BedBrightness", "Time", "LevelMin", "LevelRange", "BedMin", "BedRange", "MaxFlow", "HasHeights", "HeightMin", "HeightRange",
        "Origin", "PixelScale", "DeepDepth", "Tint", "ShoreBrightness", "ShoreReach", "Pivot", "BandStart", "BandEnd", "BandContrast", "BandTint", "DeepStart", "DeepEnd", "DeepColor", "Murk",
        "SurfaceColor", "GlintColor", "GlintSize", "GlintStretch", "RippleColor", "RippleStrength", "WaveSize", "Wobble", "ShallowWidth", "RapidsSpeed", "RoughColor", "RoughStrength", "WetDarkness", "EdgeSoftness",
        .. Enumerable.Range(0, 8).Select(i => $"Splash{i}"), .. Enumerable.Range(0, 4).Select(i => $"Contact{i}"), .. Enumerable.Range(0, 4).Select(i => $"ContactMove{i}"), "WaveOn", "WaveCell"
    ];

    private const int Room = 132;

    #endregion

    #region Structures

    /// <summary>Where the water is, for one body of it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public record struct Place(Matrix4x4 View, Matrix4x4 Back, Vector4 Corner, Vector4 Box, Vector4 Sizes, Vector2 Shift, Vector2 Screen, Vector2 South, float Flat, float TilesPerPixel, float SurfaceLevel, float Body, float IsProp, float IsFloorSeen);

    // one picture, sent again when there's another one to show
    private sealed class Picture(IntPtr device) : IDisposable
    {
        private const uint PixelSize = 8;

        private IntPtr _texture, _view;
        private int _columns, _rows;
        private Array? _shown;

        public IntPtr View => _view;

        public void Show<T>(IntPtr context, T[] values, int columns, int rows) where T : unmanaged
        {
            if (ReferenceEquals(values, _shown)) return;

            if (_columns != columns || _rows != rows)
            {
                Dispose();
                (_columns, _rows) = (columns, rows);
                _texture = D3D11.CreateTexture(device, new D3D11.TextureDesc { Width = (uint) columns, Height = (uint) rows, MipLevels = 1, ArraySize = 1, SampleCount = 1, Format = D3D11.FormatHalf4, BindFlags = D3D11.BindShaderResource });
                _view = D3D11.CreateShaderResourceView(device, _texture);
            }

            D3D11.Update<T>(context, _texture, values, (uint) columns * PixelSize);
            _shown = values;
        }

        public void Dispose()
        {
            D3D11.Release(ref _view);
            D3D11.Release(ref _texture);
            (_columns, _rows, _shown) = (0, 0, null);
        }
    }

    #endregion

    #region Fields

    private static readonly Half[] Dry = [(Half) 0, (Half) 0, (Half) 0, (Half) 1];
    private static readonly Half[] Still = [(Half) 0.5f, (Half) 0, (Half) 0, (Half) 1];

    private readonly Picture _field = new(device), _levels = new(device), _waves = new(device), _wet = new(device);
    private IntPtr _numbers;

    #endregion

    #region Methods

    /// <summary>Brings it up to date. Shift is where the water is in the pattern, in map pixels.</summary>
    public void Update(IntPtr context, WaterShown water, Vector2 shift, float pixelScale)
    {
        _field.Show(context, water.Field, water.Columns, water.Rows);
        _levels.Show(context, water.Levels, water.Columns, water.Rows);
        if (water.Wet is { } wet) _wet.Show(context, wet, water.Columns, water.Rows);
        else _wet.Show(context, Dry, 1, 1);
        if (water.Waves is { } waves) _waves.Show(context, waves, water.WaveColumns, water.WaveRows);
        else _waves.Show(context, Still, 1, 1);

        // a number never lies across two rows of four
        Span<float> numbers = stackalloc float[Room];
        numbers.Clear();
        var at = 0;
        foreach (var name in Names)
        {
            var value = name switch
            {
                // the ground's heights come from the scene, in levels
                "HasHeights" or "HeightRange" => 1.0f,
                "HeightMin" => 0.0f,
                "PixelScale" => pixelScale,
                "WaveCell" => WaterWaves.Cell * pixelScale,
                _ when name.StartsWith("Splash") || (name.StartsWith("Contact") && !name.StartsWith("ContactMove")) => (Vector4) water.Numbers[name] + new Vector4(shift, 0, 0),
                _ => water.Numbers[name]
            };
            var size = value switch { float => 1, Vector2 => 2, Vector3 => 3, _ => 4 };
            if ((at % 4) + size > 4) at = (at + 3) / 4 * 4;
            switch (value)
            {
                case float one: numbers[at] = one; break;
                case Vector2 two: two.CopyTo(numbers[at..]); break;
                case Vector3 three: three.CopyTo(numbers[at..]); break;
                case Vector4 four: four.CopyTo(numbers[at..]); break;
            }

            at += size;
        }

        if (_numbers == IntPtr.Zero) _numbers = D3D11.CreateBuffer<float>(device, new float[Room], D3D11.BindConstants, D3D11.UsageDefault);
        D3D11.Update<float>(context, _numbers, numbers);
    }

    public void Set(IntPtr context)
    {
        D3D11.SetConstants(context, 0, _numbers);
        D3D11.SetPicture(context, 2, _field.View);
        D3D11.SetPicture(context, 3, _levels.View);
        D3D11.SetPicture(context, 4, _waves.View);
        D3D11.SetPicture(context, 5, _wet.View);
    }

    public void Dispose()
    {
        _field.Dispose();
        _levels.Dispose();
        _waves.Dispose();
        _wet.Dispose();
        D3D11.Release(ref _numbers);
    }

    #endregion
}
