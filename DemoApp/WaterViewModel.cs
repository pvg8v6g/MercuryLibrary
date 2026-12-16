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

    // the wader's sheet: 48 x 96 frames with the feet on row 95, sinking 40 pixels into the water for each unit of depth
    private const int FrameWidth = 48;
    private const int FrameHeight = 96;
    private const float FeetRow = 95;
    private const float SubmergedPerDepth = 40;

    // how wide the wader is where the water meets them
    private const float BodyWidth = 22;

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
    // someone wading: the part above the water is drawn over the ground, and a copy of the part under it before the
    // water, so the water tints and bends their legs like the floor around them
    private readonly PictureBox _wader = new() { ImagePath = "Graphics/water_character.png", WaterlineSide = WaterlineSide.Above };
    private readonly PictureBox _waderUnder = new() { ImagePath = "Graphics/water_character.png", WaterlineSide = WaterlineSide.Below };
    private DispatcherTimer? _wadeTimer;

    // a trough on the bank that holds water (Graphics/trough_water.png comes from the art pipeline with the picture):
    // empty below its floor, full at its spill height, both in the picture's pixels. Drawn three times as big
    private const float TroughFloor = 8.28f;
    private const float TroughSpill = 20.57f;
    private readonly PictureBox _trough = new()
    {
        ImagePath = "Graphics/trough.png", HeldWaterPath = "Graphics/trough_water.png", X = 130, Y = 560, ScaleX = 3, ScaleY = 3,
        HeldWaterStyle = WaterStyle.Sea
    };
    private DispatcherTimer? _troughTimer;

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    public IReadOnlyList<string> Styles { get; } = [.. WaterStyle.Presets.Select(x => x.Name)];

    public string SelectedStyle
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            _water.Style = WaterStyle.Presets.First(x => x.Name == value).Style;
            _trough.HeldWaterStyle = _water.Style;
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

    // splashes make real waves instead of drawn rings
    public bool RealSplashes
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.RealSplashes = value;
        }
    }

    // how full the trough is, 0 (empty) to 1 (to the brim)
    public double TroughFill
    {
        get;
        set
        {
            if (SetField(ref field, value))
                _trough.HeldWaterLevel = value <= 0 ? 0 : (float) (TroughFloor + ((TroughSpill - TroughFloor) * value));
        }
    }

    // fills the trough over two seconds, the way the water chore does, or empties it if it's full
    public RelayCommand FillTroughCommand => new(() =>
    {
        _troughTimer?.Stop();
        var start = TroughFill;
        var target = start >= 0.99 ? 0.0 : 1.0;
        var started = DateTime.Now;
        _troughTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _troughTimer.Tick += (_, _) =>
        {
            var t = Math.Clamp((DateTime.Now - started).TotalSeconds / 2.0, 0, 1);
            TroughFill = start + ((target - start) * t * t * (3 - (2 * t)));
            if (t >= 1) _troughTimer?.Stop();
        };
        _troughTimer.Start();
    });

    // a stone dropped somewhere in the lake, as big as the splash size
    public RelayCommand DropStoneCommand => new(() => _water.Splash(560 + Random.Shared.Next(260), 520 + Random.Shared.Next(110), (float) SplashSize));


    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/water_floor.png" });
        Sprites.Add(_water);
        Sprites.Add(_ground);
        Sprites.Add(_trough);
        Sprites.Add(_water.Spray);
    }

    // the canvas is the map at full size, so where it was clicked is where it splashes
    public void SplashAt(double x, double y) => _water.Splash((float) x, (float) y, (float) SplashSize);

    // someone wades back and forth across the river; while they are in it the water rings them and ripples leave them
    private void StartWading()
    {
        Sprites.Insert(Sprites.IndexOf(_water), _waderUnder);
        Sprites.Insert(Sprites.IndexOf(_water.Spray), _wader);
        var started = DateTime.Now;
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
            var goingDown = leg < bottom - top;

            // a frame of the walk (the sheet's rows face down, left, right, up), its feet on the point
            int[] walk = [0, 1, 2, 1];
            var frame = walk[(int) (travelled / 12) % walk.Length];
            var viewport = new Rect(frame * FrameWidth, (goingDown ? 0 : 3) * FrameHeight, FrameWidth, FrameHeight);
            var depth = _water.DepthAt((float) x, (float) y);
            float? waterline = depth > 0 ? FeetRow - Math.Min(depth * SubmergedPerDepth, 44) : null;
            foreach (var picture in (PictureBox[]) [_wader, _waderUnder])
            {
                picture.Viewport = viewport;
                picture.X = (int) (x - (FrameWidth / 2.0));
                picture.Y = (int) (y - FeetRow);
                picture.Waterline = waterline;
                picture.WaterlineWidth = BodyWidth;
                picture.WaterlineCurve = BodyWidth * Water.ContactSquash / 2;
            }

            _waderUnder.Opacity = depth > 0 ? 1 : 0;

            // the water rings them where it meets them, at the waterline on their body, and its ripples come from there
            if (waterline is { } line) _water.SetContact(_wader, (float) x, (float) (y - FeetRow + line), BodyWidth);
            else _water.RemoveContact(_wader);
        };
        _wadeTimer.Start();
    }

    private void StopWading()
    {
        _wadeTimer?.Stop();
        _wadeTimer = null;
        Sprites.Remove(_wader);
        Sprites.Remove(_waderUnder);
        _water.RemoveContact(_wader);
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
