using System.Collections.ObjectModel;
using System.Numerics;
using MercuryLibrary.Enumerations;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.UI;

namespace DemoApp;

/// <summary>A 3D scene on a canvas: land with a cliff and a pond, trees, somebody walking, a campfire, day and night and weather.</summary>
public class SceneViewModel : PropertyChangedUpdater
{
    private readonly Scene _scene = new();
    private readonly SceneModel _walker = new(DemoModels.Person(new Vector4(0.1f, 0.15f, 0.45f, 1))) { IsSeenThrough = true, Contact = 0.45f };
    private readonly Weather _rain = new() { Kind = WeatherKind.Rain, Z = 5 };
    private DispatcherTimer? _timer;
    private SceneLight? _fire;
    private float _walked;

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    public double East
    {
        get;
        set
        {
            if (SetField(ref field, value)) Look();
        }
    }

    public double North
    {
        get;
        set
        {
            if (SetField(ref field, value)) Look();
        }
    }

    public double Tall
    {
        get;
        set
        {
            if (SetField(ref field, value)) Look();
        }
    } = 13;

    public double Tilt
    {
        get;
        set
        {
            if (SetField(ref field, value)) Look();
        }
    } = 30;

    public double SunWay
    {
        get;
        set
        {
            if (SetField(ref field, value)) Light();
        }
    } = 0.3;

    public bool IsNight
    {
        get;
        set
        {
            if (SetField(ref field, value)) Light();
        }
    }

    public bool HasFog
    {
        get;
        set
        {
            if (SetField(ref field, value)) _scene.Fog = value ? new Fog { Density = 0.5f } : null;
        }
    }

    public bool HasRain
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;

            if (value) Sprites.Add(_rain);
            else Sprites.Remove(_rain);
        }
    }

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        var heights = new TerrainHeights(241, 241, [.. Enumerable.Range(0, 241 * 241).Select(i => HeightAt((i % 241 / 10f) - 12, 12 - (i / 241 / 10f)))], 4.8f, 4.8f, 48);
        var land = new SceneLand
        {
            Heights = heights, At = new Vector3(-12, 12, 0), Ground = Speckled(new Vector3(62, 120, 38), 14),
            Rock = new RockSurface([new RockTexture(Speckled(new Vector3(120, 124, 122), 10))], new TerrainImage(1, 1, [0, 0, 0, 255])) { PixelsPerMetre = 48, MetresPerUnit = 1, TextureSize = 3 }
        };
        _scene.Lands.Add(land);

        var pond = new SceneWater(new Water()) { At = land.At, TilesPerLevel = 1 };
        pond.SetRegions([new WaterRegion(new Rect(12 * 48, 13 * 48, 10 * 48, 8 * 48), -1, 0, Vector2.Zero)], 1152, 1152);
        pond.Water.Level = -0.15f;
        pond.SetGround(heights);
        _scene.Waters.Add(pond);

        var tree = DemoModels.Tree();
        foreach (var (x, y) in new[] { (-8f, 2f), (-5.5f, 6), (2, 7.5f), (7, 5), (9.5f, 1), (-9, -5), (-3, -7) }) _scene.Models.Add(new SceneModel(tree) { At = On(x, y) });
        _scene.Models.Add(new SceneModel(DemoModels.Box(new Vector3(3, 2, 2), new Vector4(0.5f, 0.3f, 0.2f, 1))) { At = On(3, 2.5f) });
        _scene.Models.Add(_walker);

        // a campfire: its light and its smoke
        var fire = On(-2.5f, -2.5f) + new Vector3(0, 0, 0.3f);
        _scene.Lights.Add(_fire = new SceneLight(new PointLight { Radius = 260, Flicker = 0.4f, Color = Color.FromArgb(255, 255, 176, 96) }) { At = fire });
        var smoke = new Smoke { Looping = true, PuffSize = 36, Radius = 8, Rise = 110, Drift = 24 };
        _scene.Cards.Add(new SceneCard(smoke, new Rect(-90, -200, 190, 230)) { At = fire });

        Look();
        Light();
        Sprites.Add(new ScenePicture(_scene));
        Sprites.Add(new PictureBox { ImagePath = "Graphics/over.png", Viewport = new Rect(768, 0, 192, 192), X = 24, Y = 24, Z = 6 });
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) =>
        {
            smoke.Age += 0.016f;
            Walk();
        };
        _timer.Start();
    }

    // round in a circle, over whatever ground there is
    private void Walk()
    {
        _walked += 0.008f;
        var (sin, cos) = MathF.SinCos(_walked);
        _walker.At = On(cos * 4.5f, sin * 4.5f);
        _walker.Turn = SceneModel.Facing(new Vector2(-sin, cos));
        var scroll = _scene.Camera.Scroll(900);
        (_rain.ScrollX, _rain.ScrollY) = (scroll.X, scroll.Y);
    }

    private void Look() => _scene.Camera = new SceneCamera(new Vector3((float) East, (float) North, 0.7f), (float) Tall) { Tilt = (float) Tilt };

    private void Light()
    {
        var way = (float) SunWay;
        _scene.Sun = SceneSun.FromShadow(180 + (180 * way), 0.3f + (1.2f * MathF.Pow(1 - MathF.Sin(MathF.PI * way), 2))) with { Strength = IsNight ? 0 : 0.8f };

        // nothing to push back by day, it would only make the ground too bright
        if (_fire is not null) _fire.IsShown = IsNight;
        _scene.Darkness = IsNight ? new LightMap { Ambient = Color.FromArgb(255, 62, 74, 128) } : null;
    }

    private static Vector3 On(float x, float y) => new(x, y, HeightAt(x, y));

    // high ground to the north west, and a pond
    private static float HeightAt(float x, float y)
    {
        var high = 1.8f * Math.Clamp(0.5f + (MathF.Min(-3.5f - x + (0.2f * MathF.Sin(y * 2)), y - 3.5f + (0.2f * MathF.Sin(x * 2))) * 2.5f), 0, 1);
        var pond = Math.Clamp((3 - new Vector2(x - 5, (y + 5) * 1.3f).Length()) * 0.8f, 0, 1);
        return high - pond;
    }

    private static TerrainImage Speckled(Vector3 colour, int strength)
    {
        const int size = 512;
        var random = new Random(3);
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var light = random.Next(-strength, strength + 1);
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = ((byte) (colour.X + light), (byte) (colour.Y + light), (byte) (colour.Z + light), 255);
        }

        return new TerrainImage(size, size, pixels);
    }
}
