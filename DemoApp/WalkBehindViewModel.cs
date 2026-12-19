using System.Collections.ObjectModel;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace DemoApp;

/// <summary>
/// Walking behind pre-rendered map art with no hand-cut layer over the player: a rock from a pre-rendered island with
/// the height under every pixel (behind_height.png). A SceneDepth turns the heights into where each pixel stands on the
/// ground, and the walker (on grass one level up) is hidden wherever the rock stands nearer the camera than their feet.
/// </summary>
public class WalkBehindViewModel : PropertyChangedUpdater
{
    // the island's renders: cos(40 degrees) / 0.0207 m a pixel is 37 rows a metre, 185 rows a 5 m level
    private const float RowsPerLevel = 185.0f;

    // the walker's sheet: 48 x 96 frames with the feet on row 95
    private const int FrameWidth = 48;
    private const int FrameHeight = 96;
    private const float FeetRow = 95;

    // the walk: down the east side of the rock, west along its south face, north into it and back
    private static readonly Point[] Path = [new(830, 150), new(830, 560), new(620, 560), new(620, 400), new(620, 560), new(830, 560)];

    // the scene is drawn this far up the canvas, so the rock's south face shows
    private const int Top = -260;

    private readonly SceneDepth _depth = new() { RowsPerUnit = RowsPerLevel, Y = Top };
    private readonly PictureBox _walker = new() { ImagePath = "Graphics/water_character.png" };
    private readonly PictureBox _parallax = new() { ImagePath = "Graphics/behind_parallax.png", Y = Top };
    private DispatcherTimer? _timer;

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    // the level of the grass the walker is on
    public double Level
    {
        get;
        set => SetField(ref field, value);
    } = 1.0;

    // pixel by pixel from the heights; off, the walker is drawn over everything as without data
    public bool UseDepth
    {
        get;
        set
        {
            if (SetField(ref field, value)) Rebuild();
        }
    } = true;

    // the old way: the hand-cut layer of rock drawn over the player
    public bool ShowParallax
    {
        get;
        set
        {
            if (SetField(ref field, value)) Rebuild();
        }
    }

    public double Speed
    {
        get;
        set => SetField(ref field, value);
    } = 60;

    public async Task LoadAsync()
    {
        if (Sprites.Count > 0) return;

        _depth.Heights = await SceneHeights.LoadAsync("Graphics/behind_height.png");
        Rebuild();
        StartWalking();
    }

    private void Rebuild()
    {
        Sprites.Clear();
        Sprites.Add(new PictureBox { ImagePath = "Graphics/behind_ground.png", Y = Top });
        if (UseDepth) Sprites.Add(_depth);
        Sprites.Add(_walker);
        if (ShowParallax) Sprites.Add(_parallax);
    }

    private void StartWalking()
    {
        var travelled = 0.0;
        var last = DateTime.Now;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _timer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            travelled += (now - last).TotalSeconds * Speed;
            last = now;
            var (x, y, dx, dy) = Along(travelled);

            // a frame of the walk (the sheet's rows face down, left, right, up), its feet on the point
            int[] walk = [0, 1, 2, 1];
            var frame = walk[(int) (travelled / 12) % walk.Length];
            var row = Math.Abs(dx) > Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy > 0 ? 0 : 3);
            _walker.Viewport = new Rect(frame * FrameWidth, row * FrameHeight, FrameWidth, FrameHeight);
            _walker.X = (int) (x - (FrameWidth / 2.0));
            _walker.Y = (int) (y - FeetRow) + Top;

            // where they stand on the ground: their feet's row, lifted by the level of the surface they're on
            _walker.GroundRow = (float) ((int) y + (Level * RowsPerLevel));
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
}
