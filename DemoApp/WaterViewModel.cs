using System.Collections.ObjectModel;
using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace DemoApp;

/// <summary>
/// A river running east, down a short rapids and south into a still lake. The floor picture is drawn first, the water
/// over it, then the ground with the hole the water shows through. Heights: the banks are 0, the river's floor about -0.9,
/// the lake's -2. The river is three rectangles in one body of water, so they drain together; the lake is a body of its
/// own with its own level.
/// </summary>
public class WaterViewModel : PropertyChangedUpdater
{
    private const float FullLevel = -0.15f;
    private const float EmptyLevel = -1.6f;

    private readonly Water _water = new()
    {
        Width = 1008,
        Height = 720,
        Level = FullLevel,
        Regions =
        [
            new WaterRegion(new Rect(0, 150, 620, 130), -0.9f, 0, new Vector2(45, 0), 34, "River"),
            new WaterRegion(new Rect(600, 150, 160, 130), -0.45f, 0, new Vector2(110, 25), 30, "River"),
            new WaterRegion(new Rect(640, 260, 120, 200), -0.8f, 0, new Vector2(0, 70), 30, "River"),
            new WaterRegion(new Rect(360, 420, 620, 290), -2.0f, 0, Vector2.Zero, 130, "Lake")
        ]
    };

    private readonly PictureBox _ground = new() { ImagePath = "Graphics/water_ground.png" };
    private readonly PictureBox _wader = new() { ImagePath = "Graphics/water_wader.png" };
    private DispatcherTimer? _wadeTimer;

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    public IReadOnlyList<string> Styles { get; } = [.. WaterStyle.Presets.Select(x => x.Name)];

    public string SelectedStyle
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.Style = WaterStyle.Presets.First(x => x.Name == value).Style;
        }
    } = "Sea";

    // the two bodies of water, each with its own level
    public IReadOnlyList<WaterBodyModel> Bodies { get; }

    public WaterViewModel()
    {
        Bodies =
        [
            new WaterBodyModel(_water, "River", "River (three areas that drain together)", -0.95, FullLevel, () => Seconds),
            new WaterBodyModel(_water, "Lake", "Lake (drains on its own)", EmptyLevel, FullLevel, () => Seconds)
        ];
    }

    // seconds a drain or fill takes
    public double Seconds
    {
        get;
        set => SetField(ref field, value);
    } = 8;

    public bool ShowGround
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            if (value) Sprites.Insert(Sprites.IndexOf(_water) + 1, _ground);
            else Sprites.Remove(_ground);
        }
    } = true;

    public bool ShowRipples
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.ShowRipples = value;
        }
    } = true;

    // how big a click's splash is: 0.3 a footstep, 1 a stone dropped in, 2 a boulder
    public double SplashSize
    {
        get;
        set => SetField(ref field, value);
    } = 1;

    public bool IsWading
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            if (value) StartWading();
            else StopWading();
        }
    }

    // a stone dropped somewhere in the lake, as big as the splash size
    public RelayCommand DropStoneCommand => new(() => _water.Splash(560 + Random.Shared.Next(260), 520 + Random.Shared.Next(110), (float) SplashSize));


    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/water_floor.png" });
        Sprites.Add(_water);
        Sprites.Add(_ground);
        Sprites.Add(_water.Spray);
    }

    // the canvas is the map at full size, so where it was clicked is where it splashes
    public void SplashAt(double x, double y) => _water.Splash((float) x, (float) y, (float) SplashSize);

    // someone wades back and forth across the river, splashing with each step while their feet are in the water
    private void StartWading()
    {
        Sprites.Insert(Sprites.IndexOf(_water.Spray), _wader);
        var started = DateTime.Now;
        var lastStep = 0.0;
        _wadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _wadeTimer.Tick += (_, _) =>
        {
            // 45 pixels a second from the north bank to the south and back
            const double top = 95;
            const double bottom = 330;
            var travelled = (DateTime.Now - started).TotalSeconds * 45;
            var leg = travelled % ((bottom - top) * 2);
            var y = top + (leg < bottom - top ? leg : ((bottom - top) * 2) - leg);
            const double x = 300;
            _wader.X = (int) (x - 8);
            _wader.Y = (int) (y - 24);

            // a step every 16 pixels, a little bigger the deeper it is
            if (travelled - lastStep < 16) return;
            lastStep = travelled;
            var depth = _water.DepthAt((float) x, (float) y);
            if (depth > 0.02f) _water.Splash((float) x, (float) y, 0.25f + Math.Min(0.25f, depth * 0.4f));
        };
        _wadeTimer.Start();
    }

    private void StopWading()
    {
        _wadeTimer?.Stop();
        _wadeTimer = null;
        Sprites.Remove(_wader);
    }

}

/// <summary>
/// One body of water in the demo: its level on a slider, and Drain and Fill easing it there over the chosen seconds.
/// </summary>
public class WaterBodyModel : PropertyChangedUpdater
{
    private readonly Water _water;
    private readonly string _body;
    private readonly double _empty;
    private readonly double _full;
    private readonly Func<double> _seconds;
    private DispatcherTimer? _timer;

    public WaterBodyModel(Water water, string body, string title, double empty, double full, Func<double> seconds)
    {
        _water = water;
        _body = body;
        _empty = empty;
        _full = full;
        _seconds = seconds;
        Title = title;
        Level = full;
    }

    public string Title { get; }

    public double Level
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.SetLevel(_body, (float) value);
        }
    }

    public RelayCommand DrainCommand => new(() => MoveLevel(_empty));

    public RelayCommand FillCommand => new(() => MoveLevel(_full));

    // eases the level to the target over the chosen seconds, so you can watch it drain or fill
    private void MoveLevel(double target)
    {
        _timer?.Stop();
        var start = Level;
        var started = DateTime.Now;
        var seconds = Math.Max(_seconds(), 0.1);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _timer.Tick += (_, _) =>
        {
            var t = Math.Clamp((DateTime.Now - started).TotalSeconds / seconds, 0, 1);
            var eased = t * t * (3 - (2 * t));
            Level = start + ((target - start) * eased);
            if (t >= 1) _timer?.Stop();
        };
        _timer.Start();
    }
}
