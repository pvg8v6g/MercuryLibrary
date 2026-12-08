using System.Collections.ObjectModel;
using MercuryLibrary.Enumerations;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace DemoApp;

/// <summary>
/// Day and night with lamps: a clock colours the light map's darkness, and three lamps push it back. Untick Light Map
/// to see the old way (the lamps added over the darkened scene) for comparison.
/// </summary>
public class DayNightViewModel : PropertyChangedUpdater
{
    #region Constants

    // the glow picture is 256 pixels across
    private const int GlowSize = 256;

    // the darkness through the day: hour and colour, wrapping from midnight round to midnight
    private static readonly (double Hour, Color Color)[] Sky =
    [
        (0, Color.FromArgb(255, 38, 46, 92)),
        (4.5, Color.FromArgb(255, 44, 52, 100)),
        (6, Color.FromArgb(255, 150, 120, 150)),
        (7, Color.FromArgb(255, 255, 196, 160)),
        (9, Color.FromArgb(255, 255, 255, 255)),
        (16.5, Color.FromArgb(255, 255, 255, 255)),
        (18.5, Color.FromArgb(255, 245, 165, 120)),
        (20, Color.FromArgb(255, 90, 80, 130)),
        (21.5, Color.FromArgb(255, 38, 46, 92)),
        (24, Color.FromArgb(255, 38, 46, 92))
    ];

    #endregion

    #region Fields

    private readonly LightMap _lightMap = new() { Z = 150 };

    // fog under the light map, so the night darkens it and the lamps light it
    private readonly Fog _fog = new() { Z = 140, Intensity = 0, Density = 0.6f };

    // the lamps, by where their middles are on the canvas
    private readonly (PictureBox Picture, int X, int Y)[] _lamps =
    [
        (new PictureBox(), 260, 260),
        (new PictureBox(), 700, 380),
        (new PictureBox(), 420, 680)
    ];

    private readonly Random _random = new();
    private DispatcherTimer? _timer;
    private int _tick;
    private double _flicker = 1;
    private double _flickerTarget = 1;

    #endregion

    #region Properties

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    // 0 to 24
    public double Hour
    {
        get;
        set
        {
            if (SetField(ref field, value)) OnPropertyChanged(nameof(HourText));
        }
    } = 22;

    public string HourText => $"{(int) Hour:00}:{(int) (Hour % 1 * 60):00}";

    // ticked, the clock runs a day in a minute
    public bool ClockRuns
    {
        get;
        set => SetField(ref field, value);
    }

    // unticked draws the lamps the old way, added over the darkened scene
    public bool UseLightMap
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // the share of each lamp also added over the scene as a glow
    public double Glow
    {
        get;
        set => SetField(ref field, value);
    } = 0.2;

    // the lamp's brightness (its opacity)
    public double LampBrightness
    {
        get;
        set => SetField(ref field, value);
    } = 1;

    // how far the light reaches, in pixels from the middle
    public double LampReach
    {
        get;
        set => SetField(ref field, value);
    } = 220;

    public Color LampColor
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 255, 190, 120);

    public bool Flickers
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // ticked, the lamps fade out by day the way the game's night-only light layers do
    public bool LampsOnlyAtNight
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // ticked fades fog in over the map, under the darkness
    public bool ShowFog
    {
        get;
        set => SetField(ref field, value);
    }

    #endregion

    #region Private Methods

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/under.png" });

        // a character standing by the first lamp, the first frame of the sheet at double size
        Sprites.Add(new PictureBox
        {
            ImagePath = "Graphics/moving.png",
            Viewport = new Windows.Foundation.Rect(0, 0, 48, 48),
            X = 236,
            Y = 300,
            ScaleX = 2,
            ScaleY = 2
        });

        Sprites.Add(_fog);
        Sprites.Add(_lightMap);
        foreach (var lamp in _lamps)
        {
            lamp.Picture.ImagePath = "Graphics/glow.png";
            lamp.Picture.BlendMode = BlendMode.LinearDodge;
            lamp.Picture.TintStrength = 1;
            Sprites.Add(lamp.Picture);
        }

        Update();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _timer.Tick += (_, _) => Update();
        _timer.Start();
    }

    // runs every update: moves the clock, colours the darkness, sizes, colours and flickers the lamps
    private void Update()
    {
        if (ClockRuns) Hour = (Hour + (24.0 / 3600.0)) % 24;

        var ambient = SkyAt(Hour);
        _lightMap.Ambient = ambient;
        _lightMap.Glow = (float) Glow;
        _fog.Intensity = Math.Clamp(_fog.Intensity + (ShowFog ? 0.01f : -0.01f), 0, 1);

        // how dark it is, 0 by day and 1 at night, from the darkness' brightness
        var night = 1.0 - (((ambient.R + ambient.G + ambient.B) / 3.0) - 64.0) / (255.0 - 64.0);
        var shown = LampsOnlyAtNight ? Math.Clamp(night, 0, 1) : 1;

        var flicker = Flicker();
        var scale = (float) (LampReach * 2 / GlowSize);
        foreach (var (picture, x, y) in _lamps)
        {
            picture.IsLight = UseLightMap;
            picture.TintColor = LampColor;
            picture.ScaleX = scale;
            picture.ScaleY = scale;
            picture.X = x - (GlowSize / 2);
            picture.Y = y - (GlowSize / 2);
            picture.Opacity = (float) (LampBrightness * shown * flicker);
        }
    }

    // a slow drift and a quicker wobble, down to 80% at the lowest, the way the game's Light layer flickers
    private double Flicker()
    {
        if (!Flickers) return 1;

        _tick++;
        if (_tick % 9 == 0) _flickerTarget = 1.0 - (_random.NextDouble() * 0.6);
        _flicker += (_flickerTarget - _flicker) * 0.15;
        var wobble = 0.5 + (0.25 * Math.Sin(_tick * 0.37)) + (0.25 * Math.Sin((_tick * 0.83) + 1.3));
        var level = Math.Clamp((0.55 * _flicker) + (0.45 * wobble), 0, 1);
        return 1.0 - (0.2 * (1.0 - level));
    }

    // the darkness' colour at an hour, blended between the two nearest points of the day
    private static Color SkyAt(double hour)
    {
        for (var i = 0; i < Sky.Length - 1; i++)
        {
            var (fromHour, from) = Sky[i];
            var (toHour, to) = Sky[i + 1];
            if (hour > toHour) continue;

            var t = (hour - fromHour) / (toHour - fromHour);
            return Color.FromArgb(255, Mix(from.R, to.R, t), Mix(from.G, to.G, t), Mix(from.B, to.B, t));
        }

        return Sky[^1].Color;
    }

    private static byte Mix(byte from, byte to, double t) => (byte) Math.Round(from + ((to - from) * t));

    #endregion
}
