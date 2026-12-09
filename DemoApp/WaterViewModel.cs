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
/// the lake's -2.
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
            new WaterRegion(new Rect(0, 150, 620, 130), -0.9f, 0, new Vector2(45, 0), 34),
            new WaterRegion(new Rect(600, 150, 160, 130), -0.45f, 0, new Vector2(110, 25), 30),
            new WaterRegion(new Rect(640, 260, 120, 200), -0.8f, 0, new Vector2(0, 70), 30),
            new WaterRegion(new Rect(360, 420, 620, 290), -2.0f, 0, Vector2.Zero, 130)
        ]
    };

    private readonly PictureBox _ground = new() { ImagePath = "Graphics/water_ground.png" };
    private DispatcherTimer? _timer;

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

    public double Level
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.Level = (float) value;
        }
    } = FullLevel;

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

    public bool ShowFoam
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.ShowFoam = value;
        }
    } = true;

    public RelayCommand DrainCommand => new(() => MoveLevel(EmptyLevel));

    public RelayCommand FillCommand => new(() => MoveLevel(FullLevel));

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/water_floor.png" });
        Sprites.Add(_water);
        Sprites.Add(_ground);

        // the foam laps over the ground, so it goes after it
        Sprites.Add(_water.FoamLayer);
    }

    // eases the level to the target over the chosen seconds, so you can watch it drain or fill
    private void MoveLevel(double target)
    {
        _timer?.Stop();
        var start = Level;
        var started = DateTime.Now;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _timer.Tick += (_, _) =>
        {
            var t = Math.Clamp((DateTime.Now - started).TotalSeconds / Math.Max(Seconds, 0.1), 0, 1);
            var eased = t * t * (3 - (2 * t));
            Level = start + ((target - start) * eased);
            if (t >= 1) _timer?.Stop();
        };
        _timer.Start();
    }
}
