using System.Collections.ObjectModel;
using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.UI;

namespace DemoApp;

/// <summary>
/// Character shadows drawn from the characters' own pictures (CharacterShadow), on the Walk Behind rock with its heights.
/// Three characters: one walks round the rock and two stand by the torch. Each has a soft oval under the feet, a shadow
/// from the sun by day or the moon by night (it turns from west to north to east and stretches near the horizon), and a
/// shadow thrown away from the torch at night. The torch's shadow only shows where PointLight.ReachAt says its light
/// gets to them, so stepping behind the rock takes it away. Run the clock to watch a whole day go by.
/// </summary>
public class ShadowsViewModel : PropertyChangedUpdater
{
    #region Constants

    // the island's renders: 185 rows a 5 m level
    private const float RowsPerLevel = 185.0f;

    // the scene is drawn this far up the canvas, so the gorge shows
    private const int Top = -180;

    // the characters' sheet: 48 x 96 frames with the feet on row 95
    private const int FrameWidth = 48;
    private const int FrameHeight = 96;
    private const float FeetRow = 95;

    // the plateau the characters stand on is one level up
    private const float GroundHeight = 1.0f;

    // where the torch's light is judged on a character (their chest), pixels above the feet
    private const float Chest = 40;

    // the sun is up from 6 to 20; night falls over the two hours either side
    private const double Sunrise = 6;
    private const double Sunset = 20;

    // the walk: down the east side of the rock, west along its south face, north into it and back
    private static readonly Point[] Path = [new(830, 150), new(830, 560), new(620, 560), new(620, 400), new(620, 560), new(830, 560)];

    // the two who stand still on the plateau east of the rock, facing west
    private static readonly (Point Feet, int Row)[] Standing = [(new Point(900, 470), 1), (new Point(900, 330), 1)];

    private static readonly Color Night = Color.FromArgb(255, 34, 40, 82);
    private static readonly Color Dusk = Color.FromArgb(255, 224, 160, 124);

    #endregion

    #region Fields

    private readonly LightMap _lightMap = new() { Glow = 0.2f };
    private readonly SceneDepth _depth = new() { RowsPerUnit = RowsPerLevel, Y = Top };
    private readonly List<(PictureBox Picture, CharacterShadow Shadow)> _characters = [];
    private readonly PointLight _torch = new()
    {
        GroundX = 760, GroundY = 430, Elevation = 0.3f, Radius = 460, Color = Color.FromArgb(255, 255, 176, 96), Flicker = 0.5f, Seed = 1, Y = Top,
        RowsPerUnit = RowsPerLevel
    };

    // the rock's own shadows from the sun and moon, worked out from its heights
    private readonly SunShadow _rockShadow = new() { RowsPerUnit = RowsPerLevel, Y = Top };

    private SceneHeights? _heights;
    private DispatcherTimer? _timer;

    #endregion

    #region Properties

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    // the hour of the day, 0 to 24
    public double Hour
    {
        get;
        set => SetField(ref field, ((value % 24) + 24) % 24);
    } = 15;

    // the clock runs: an hour every two seconds
    public bool ClockRuns
    {
        get;
        set => SetField(ref field, value);
    }

    public double Contact
    {
        get;
        set => SetField(ref field, value);
    } = 0.35;

    public bool Sun
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // the rock throws its own shadows from the sun, from its heights
    public bool RockShadows
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public double SunStrength
    {
        get;
        set => SetField(ref field, value);
    } = 0.3;

    // the moon's shadow at night, off by default: with a torch lit, two shadows each reads as too much
    public bool Moon
    {
        get;
        set => SetField(ref field, value);
    }

    public double MoonStrength
    {
        get;
        set => SetField(ref field, value);
    } = 0.35;

    public bool TorchShadows
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public double TorchStrength
    {
        get;
        set => SetField(ref field, value);
    } = 0.5;

    public double TorchX
    {
        get => _torch.GroundX;
        set
        {
            _torch.GroundX = (float) value;
            OnPropertyChanged();
        }
    }

    public double TorchY
    {
        get => _torch.GroundY;
        set
        {
            _torch.GroundY = (float) value;
            OnPropertyChanged();
        }
    }

    // how high the torch is held, in levels: higher throws shorter shadows
    public double TorchHeight
    {
        get => _torch.Elevation;
        set
        {
            _torch.Elevation = (float) value;
            OnPropertyChanged();
        }
    }

    public double Softness
    {
        get;
        set => SetField(ref field, value);
    } = 1.5;

    public double TipFade
    {
        get;
        set => SetField(ref field, value);
    } = 0.35;

    #endregion

    #region Methods

    public async Task LoadAsync()
    {
        if (Sprites.Count > 0) return;

        _heights = await SceneHeights.LoadAsync("Graphics/behind_height.png");
        _depth.Heights = _heights;
        _torch.Heights = _heights;
        _rockShadow.Heights = _heights;

        // the walker first, then the two who stand
        for (var i = 0; i <= Standing.Length; i++)
        {
            var picture = new PictureBox { ImagePath = "Graphics/water_character.png" };
            var shadow = new CharacterShadow { ImagePath = picture.ImagePath, FeetRow = FeetRow, ContactWidth = 24, ContactHeight = 8 };
            _characters.Add((picture, shadow));
        }

        for (var i = 0; i < Standing.Length; i++) Place(_characters[i + 1].Picture, Standing[i].Feet.X, Standing[i].Feet.Y, 1, Standing[i].Row);

        Sprites.Add(new PictureBox { ImagePath = "Graphics/behind_ground.png", Y = Top });
        Sprites.Add(_rockShadow);
        Sprites.Add(_depth);
        foreach (var (_, shadow) in _characters) Sprites.Add(shadow);
        foreach (var (picture, _) in _characters) Sprites.Add(picture);
        Sprites.Add(_lightMap);
        Sprites.Add(_torch);
        Start();
    }

    #endregion

    #region Private Methods

    private void Start()
    {
        var travelled = 0.0;
        var last = DateTime.Now;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _timer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            var elapsed = (now - last).TotalSeconds;
            last = now;

            if (ClockRuns) Hour += elapsed * 0.5;

            // the walker goes round the rock, past the torch and into the rock's shadow
            travelled += elapsed * 60;
            var (wx, wy, dx, dy) = Along(travelled);
            int[] walk = [0, 1, 2, 1];
            var frame = walk[(int) (travelled / 12) % walk.Length];
            var row = Math.Abs(dx) > Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy > 0 ? 0 : 3);
            Place(_characters[0].Picture, wx, wy, frame, row);

            var night = Nightfall();
            ApplyNight(night);

            // the rock's shadows follow the same sun as the characters'
            var sky = Sun && RockShadows ? Sky() : null;
            _rockShadow.Opacity = sky?.Opacity ?? 0.0f;
            if (sky is { } cast)
            {
                _rockShadow.Direction = cast.Direction;
                _rockShadow.Length = cast.Length;
            }

            foreach (var (picture, shadow) in _characters) Shade(picture, shadow, night);
        };
        _timer.Start();
    }

    // a character's frame with the feet on the spot, hidden behind the art nearer the camera
    private static void Place(PictureBox picture, double x, double y, int frame, int row)
    {
        picture.Viewport = new Rect(frame * FrameWidth, row * FrameHeight, FrameWidth, FrameHeight);
        picture.X = (int) (x - (FrameWidth / 2.0));
        picture.Y = (int) (y - FeetRow) + Top;
        picture.GroundRow = (float) ((int) y + (GroundHeight * RowsPerLevel));
    }

    // the shadow stands where the character stands, with the sun's or moon's shadow and the torch's
    private void Shade(PictureBox picture, CharacterShadow shadow, double night)
    {
        shadow.Viewport = picture.Viewport;
        shadow.X = picture.X;
        shadow.Y = picture.Y;
        shadow.GroundRow = picture.GroundRow;
        shadow.Contact = (float) Contact;
        shadow.Softness = (float) Softness;
        shadow.TipFade = (float) TipFade;

        var casts = new List<ShadowCast>();
        if (Sun && Sky() is { } sky)
        {
            // standing in the rock's shadow, the sun doesn't reach them to throw one of their own
            var feet = new Vector2(picture.X + (FrameWidth / 2.0f), picture.Y - Top + FeetRow + (GroundHeight * RowsPerLevel));
            var shaded = RockShadows ? _rockShadow.ShadeAt(feet, GroundHeight + (Chest / RowsPerLevel)) : 0.0f;
            if (shaded < 0.99f) casts.Add(sky with { Opacity = sky.Opacity * (1.0f - shaded) });
        }
        if (TorchShadows && Torch(picture, night) is { } torch) casts.Add(torch);
        shadow.Casts = casts;
    }

    // west in the morning, north at midday, east in the evening; long near the horizon, short overhead. The moon does
    // the same through the night
    private ShadowCast? Sky()
    {
        var day = Span(Sunrise, Sunset, Hour);
        if (day is null && !Moon) return null;
        var (t, strength) = day is { } d ? (d, SunStrength) : (Span(Sunset, Sunrise + 24, Hour) ?? Span(Sunset - 24, Sunrise, Hour) ?? 0.5, MoonStrength);
        var up = Math.Sin(Math.PI * t);
        var opacity = strength * SmoothStep(0.0, 0.15, up);
        if (opacity <= 0.005) return null;

        var length = 0.3 + (1.2 * Math.Pow(1.0 - up, 2.0));
        return new ShadowCast((float) (180.0 + (180.0 * t)), (float) length, (float) opacity);
    }

    // away from the torch, as far as its light reaches the character's chest (none behind the rock)
    private ShadowCast? Torch(PictureBox picture, double night)
    {
        if (night <= 0 || picture.Viewport is not { } viewport) return null;

        var feet = new Vector2(picture.X + (FrameWidth / 2.0f), picture.Y - Top + FeetRow);
        var away = feet - new Vector2(_torch.GroundX, _torch.GroundY);
        var distance = away.Length();
        if (distance < 4 || distance > _torch.Radius) return null;

        var reach = _torch.ReachAt(feet - new Vector2(0, Chest), GroundHeight + (Chest / RowsPerLevel));
        var strength = Math.Min(1f, _torch.Intensity * _torch.Opacity) * reach;
        if (strength <= 0.01f) return null;

        var above = _torch.Elevation * RowsPerLevel;
        var tall = (float) viewport.Height * 0.85f;
        var length = above > tall * 1.05f ? distance / (above - tall) : 0.5f + (distance / _torch.Radius);
        var direction = MathF.Atan2(away.Y, away.X) * 180f / MathF.PI;
        return new ShadowCast(direction, Math.Clamp(length, 0.3f, 1.6f), (float) (TorchStrength * night) * strength);
    }

    // 0 by day, 1 by night, blending over the two hours either side of sunrise and sunset
    private double Nightfall()
    {
        var h = Hour;
        if (h >= Sunrise + 2 && h <= Sunset - 2) return 0;
        if (h >= Sunset || h <= Sunrise) return 1;
        return h < 12 ? (Sunrise + 2 - h) / 2.0 : (h - (Sunset - 2)) / 2.0;
    }

    // the night's tint, through dusk's warm colour on the way, and the torch lit as far as night has fallen
    private void ApplyNight(double night)
    {
        static byte Mix(byte a, byte b, double t) => (byte) Math.Round(a + ((b - a) * t));
        var dusk = 1.0 - Math.Abs((night * 2.0) - 1.0);
        var tint = night < 0.5
            ? Color.FromArgb(255, Mix(255, Dusk.R, dusk), Mix(255, Dusk.G, dusk), Mix(255, Dusk.B, dusk))
            : Color.FromArgb(255, Mix(Dusk.R, Night.R, (night - 0.5) * 2), Mix(Dusk.G, Night.G, (night - 0.5) * 2), Mix(Dusk.B, Night.B, (night - 0.5) * 2));
        _lightMap.Ambient = tint;
        _torch.Intensity = (float) night;
    }

    // how far through from one hour to the other the hour is, 0 to 1, or null when it's outside them
    private static double? Span(double from, double to, double hour)
    {
        foreach (var h in (double[]) [hour, hour + 24, hour - 24])
        {
            if (h >= from && h <= to) return (h - from) / (to - from);
        }

        return null;
    }

    private static double SmoothStep(double from, double to, double x)
    {
        var t = Math.Clamp((x - from) / (to - from), 0.0, 1.0);
        return t * t * (3.0 - (2.0 * t));
    }

    // the point that far round the path (it loops), and which way it's heading
    private static (double X, double Y, double Dx, double Dy) Along(double distance)
    {
        var total = 0.0;
        for (var i = 0; i < Path.Length; i++) total += Length(Path[i], Path[(i + 1) % Path.Length]);
        var d = distance % total;
        for (var i = 0; i < Path.Length; i++)
        {
            var a = Path[i];
            var b = Path[(i + 1) % Path.Length];
            var length = Length(a, b);
            if (d <= length && length > 0)
            {
                var t = d / length;
                return (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t), b.X - a.X, b.Y - a.Y);
            }

            d -= length;
        }

        return (Path[0].X, Path[0].Y, 0, 1);
    }

    private static double Length(Point a, Point b) => Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y)));

    #endregion
}
