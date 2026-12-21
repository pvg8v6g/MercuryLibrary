using System.Collections.ObjectModel;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.UI;

namespace DemoApp;

/// <summary>
/// Lights made from code at night on pre-rendered map art with heights (the Walk Behind rock): a torch on the grass east
/// of the rock, a campfire down in the gorge and a crystal on the low grass to the west. Each lights the world in 3D from
/// the heights, so the rock throws long shadows away from them and the gorge walls hold the campfire in. Pick a light to
/// change it, or let it circle to watch its shadows swing round.
/// </summary>
public class LightsViewModel : PropertyChangedUpdater
{
    #region Constants

    // the island's renders: 185 rows a 5 m level
    private const float RowsPerLevel = 185.0f;

    // the scene is drawn this far up the canvas, so the gorge shows
    private const int Top = -180;

    // the walker's sheet: 48 x 96 frames with the feet on row 95
    private const int FrameWidth = 48;
    private const int FrameHeight = 96;
    private const float FeetRow = 95;

    // the walk: down the east side of the rock, west along its south face, north into it and back
    private static readonly Point[] Path = [new(830, 150), new(830, 560), new(620, 560), new(620, 400), new(620, 560), new(830, 560)];

    private static readonly Color Night = Color.FromArgb(255, 34, 40, 82);

    #endregion

    #region Fields

    private readonly LightMap _lightMap = new() { Glow = 0.2f };
    private readonly SceneDepth _depth = new() { RowsPerUnit = RowsPerLevel, Y = Top };
    private readonly PictureBox _walker = new() { ImagePath = "Graphics/water_character.png" };
    private readonly Dictionary<string, (float X, float Y)> _homes = [];
    private SceneHeights? _heights;
    private DispatcherTimer? _timer;

    #endregion

    #region Properties

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public ObservableCollection<string> LightNames { get; } = ["Torch", "Campfire", "Crystal"];

    private Dictionary<string, PointLight> Lights { get; } = new()
    {
        ["Torch"] = new PointLight
        {
            GroundX = 760, GroundY = 430, Elevation = 0.3f, Radius = 460, Color = Color.FromArgb(255, 255, 176, 96), Flicker = 0.5f, Seed = 1, Y = Top
        },
        ["Campfire"] = new PointLight
        {
            GroundX = 455, GroundY = 840, Elevation = 0.1f, Radius = 320, Color = Color.FromArgb(255, 255, 140, 60), Flicker = 0.9f, FlickerSpeed = 1.4f,
            Seed = 2, Y = Top
        },
        ["Crystal"] = new PointLight
        {
            GroundX = 140, GroundY = 300, Elevation = 0.15f, Radius = 300, Color = Color.FromArgb(255, 110, 200, 255), Softness = 1.0f, Y = Top
        }
    };

    public string SelectedName
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            foreach (var name in (string[]) [nameof(LightX), nameof(LightY), nameof(Elevation), nameof(Radius), nameof(Intensity), nameof(Softness),
                         nameof(Flicker), nameof(ConeWidth), nameof(ConeDirection), nameof(CastsShadows), nameof(IsOn)])
            {
                OnPropertyChanged(name);
            }
        }
    } = "Torch";

    private PointLight Selected => Lights[SelectedName];

    // how dark the night is: 0 is daylight, 1 the deep blue of midnight
    public double Darkness
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyDarkness();
        }
    } = 1.0;

    // the lights read the heights: off, every light is a soft circle on flat ground
    public bool UseHeights
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyHeights();
        }
    } = true;

    // how much the way each surface faces a light matters, for every light (0 lights every surface the same)
    public double Facing
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            foreach (var light in Lights.Values) light.Facing = (float) value;
        }
    } = 1.0;

    // the selected light goes round in a circle
    public bool Circle
    {
        get;
        set
        {
            if (!SetField(ref field, value) || value) return;
            var (x, y) = _homes[SelectedName];
            Selected.GroundX = x;
            Selected.GroundY = y;
        }
    }

    public bool IsOn
    {
        get => Selected.Opacity > 0;
        set
        {
            Selected.Opacity = value ? 1.0f : 0.0f;
            OnPropertyChanged();
        }
    }

    public double LightX
    {
        get => Selected.GroundX;
        set
        {
            Selected.GroundX = (float) value;
            _homes[SelectedName] = (Selected.GroundX, _homes[SelectedName].Y);
            OnPropertyChanged();
        }
    }

    public double LightY
    {
        get => Selected.GroundY;
        set
        {
            Selected.GroundY = (float) value;
            _homes[SelectedName] = (_homes[SelectedName].X, Selected.GroundY);
            OnPropertyChanged();
        }
    }

    public double Elevation
    {
        get => Selected.Elevation;
        set
        {
            Selected.Elevation = (float) value;
            OnPropertyChanged();
        }
    }

    public double Radius
    {
        get => Selected.Radius;
        set
        {
            Selected.Radius = (float) value;
            OnPropertyChanged();
        }
    }

    public double Intensity
    {
        get => Selected.Intensity;
        set
        {
            Selected.Intensity = (float) value;
            OnPropertyChanged();
        }
    }

    public double Softness
    {
        get => Selected.Softness;
        set
        {
            Selected.Softness = (float) value;
            OnPropertyChanged();
        }
    }

    public double Flicker
    {
        get => Selected.Flicker;
        set
        {
            Selected.Flicker = (float) value;
            OnPropertyChanged();
        }
    }

    public double ConeWidth
    {
        get => Selected.ConeWidth;
        set
        {
            Selected.ConeWidth = (float) value;
            OnPropertyChanged();
        }
    }

    public double ConeDirection
    {
        get => Selected.ConeDirection;
        set
        {
            Selected.ConeDirection = (float) value;
            OnPropertyChanged();
        }
    }

    public bool CastsShadows
    {
        get => Selected.CastsShadows;
        set
        {
            Selected.CastsShadows = value;
            OnPropertyChanged();
        }
    }

    #endregion

    #region Methods

    public async Task LoadAsync()
    {
        if (Sprites.Count > 0) return;

        _heights = await SceneHeights.LoadAsync("Graphics/behind_height.png");
        _depth.Heights = _heights;
        foreach (var (name, light) in Lights) _homes[name] = (light.GroundX, light.GroundY);
        ApplyHeights();
        ApplyDarkness();

        Sprites.Add(new PictureBox { ImagePath = "Graphics/behind_ground.png", Y = Top });
        Sprites.Add(_depth);
        Sprites.Add(_walker);
        Sprites.Add(_lightMap);
        foreach (var light in Lights.Values) Sprites.Add(light);
        Start();
    }

    private void ApplyDarkness()
    {
        var d = Math.Clamp(Darkness, 0, 1);
        byte Mix(byte night) => (byte) Math.Round(255 + ((night - 255) * d));
        _lightMap.Ambient = Color.FromArgb(255, Mix(Night.R), Mix(Night.G), Mix(Night.B));
    }

    private void ApplyHeights()
    {
        foreach (var light in Lights.Values)
        {
            light.Heights = UseHeights ? _heights : null;
            light.RowsPerUnit = RowsPerLevel;
        }
    }

    private void Start()
    {
        var travelled = 0.0;
        var angle = 0.0;
        var last = DateTime.Now;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _timer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            var elapsed = (now - last).TotalSeconds;
            last = now;

            // the selected light circles round where it was put
            if (Circle)
            {
                angle += elapsed * 0.6;
                var (x, y) = _homes[SelectedName];
                Selected.GroundX = (float) (x + (Math.Cos(angle) * 120));
                Selected.GroundY = (float) (y + (Math.Sin(angle) * 120));
            }

            // the walker goes round the rock, through the torch's light and into the rock's shadow
            travelled += elapsed * 60;
            var (wx, wy, dx, dy) = Along(travelled);
            int[] walk = [0, 1, 2, 1];
            var frame = walk[(int) (travelled / 12) % walk.Length];
            var row = Math.Abs(dx) > Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy > 0 ? 0 : 3);
            _walker.Viewport = new Rect(frame * FrameWidth, row * FrameHeight, FrameWidth, FrameHeight);
            _walker.X = (int) (wx - (FrameWidth / 2.0));
            _walker.Y = (int) (wy - FeetRow) + Top;
            _walker.GroundRow = (float) ((int) wy + RowsPerLevel);
        };
        _timer.Start();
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
