using System.Collections.ObjectModel;
using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.UI;

namespace DemoApp;

/// <summary>
/// A dark stone room with a standing torch in the middle and a character walking circles round it. The torch's light
/// is drawn from code at its flame and stops at the walls (the room has heights). The walker throws a CharacterShadow:
/// a soft oval under the feet and a shadow straight away from the torch, turning as they go round it, darker and
/// shorter close to it, longer and fainter further out. North of the torch the walker passes behind it; their shadow
/// climbs the back wall when it reaches it.
/// </summary>
public class TorchRoomViewModel : PropertyChangedUpdater
{
    #region Constants

    // the room's art: 120 rows to one unit of height (the walls are one unit high)
    private const float RowsPerUnit = 120.0f;

    // the characters' sheet: 48 x 96 frames with the feet on row 95; rows are down, left, right, up
    private const int FrameWidth = 48;
    private const int FrameHeight = 96;
    private const float FeetRow = 95;

    // where the light is judged on the walker (their chest), pixels above the feet
    private const float Chest = 40;

    // the torch: its foot on the floor in the middle of the room, its flame 82 pixels above the foot
    private const float TorchX = 500;
    private const float TorchY = 420;
    private const int TorchWidth = 32;
    private const int TorchHeight = 96;
    private const float FlameUp = 82;

    // the walk round the torch, before Size
    private const double WalkAcross = 230;
    private const double WalkDown = 140;

    private static readonly Color Dark = Color.FromArgb(255, 22, 24, 40);

    #endregion

    #region Fields

    private readonly LightMap _lightMap = new() { Glow = 0.25f };
    private readonly SceneDepth _depth = new() { RowsPerUnit = RowsPerUnit };
    private readonly PictureBox _torch = new()
    {
        ImagePath = "Graphics/torch.png", X = (int) (TorchX - (TorchWidth / 2.0)), Y = (int) (TorchY - TorchHeight + 1), GroundRow = TorchY
    };

    private readonly CharacterShadow _torchShadow = new()
    {
        ImagePath = "Graphics/torch.png", X = (int) (TorchX - (TorchWidth / 2.0)), Y = (int) (TorchY - TorchHeight + 1), FeetRow = TorchHeight - 2,
        ContactWidth = 20, ContactHeight = 6, Contact = 0.4f, GroundRow = TorchY
    };

    private readonly PointLight _light = new()
    {
        GroundX = TorchX, GroundY = TorchY, Elevation = FlameUp / RowsPerUnit, Radius = 520, Color = Color.FromArgb(255, 255, 170, 90), Flicker = 0.45f,
        Seed = 3, RowsPerUnit = RowsPerUnit, CastsShadows = true
    };

    // the walker is drawn behind the torch north of it and in front of it south of it: one picture each side, one shown
    private readonly PictureBox _behind = new() { ImagePath = "Graphics/water_character.png" };
    private readonly PictureBox _front = new() { ImagePath = "Graphics/water_character.png" };
    private readonly CharacterShadow _shadow = new() { ImagePath = "Graphics/water_character.png", FeetRow = FeetRow, ContactWidth = 24, ContactHeight = 8 };

    private DispatcherTimer? _timer;
    private double _angle = Math.PI / 2;
    private double _stepped;

    #endregion

    #region Properties

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    // how dark the room is away from the torch, 0 to 1
    public double Darkness
    {
        get;
        set => SetField(ref field, value);
    } = 0.9;

    // how much the way each surface faces the torch matters (the back wall, the wall tops)
    public double Facing
    {
        get => _light.Facing;
        set
        {
            _light.Facing = (float) value;
            OnPropertyChanged();
        }
    }

    public bool TorchLit
    {
        get;
        set => SetField(ref field, value);
    } = true;

    public bool Walking
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // how fast they walk round, about a lap every 12 seconds at 1
    public double Speed
    {
        get;
        set => SetField(ref field, value);
    } = 1.0;

    // how big the circle they walk is
    public double Size
    {
        get;
        set => SetField(ref field, value);
    } = 1.0;

    public double Contact
    {
        get;
        set => SetField(ref field, value);
    } = 0.35;

    public double TorchStrength
    {
        get;
        set => SetField(ref field, value);
    } = 0.5;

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

        var heights = await SceneHeights.LoadAsync("Graphics/room_height.png");
        _depth.Heights = heights;
        _light.Heights = heights;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/room_ground.png" });
        Sprites.Add(_depth);
        Sprites.Add(_torchShadow);
        Sprites.Add(_shadow);
        Sprites.Add(_behind);
        Sprites.Add(_torch);
        Sprites.Add(_front);
        Sprites.Add(_lightMap);
        Sprites.Add(_light);
        Start();
    }

    #endregion

    #region Private Methods

    private void Start()
    {
        var last = DateTime.Now;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _timer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            var elapsed = (now - last).TotalSeconds;
            last = now;
            Step(elapsed);
        };
        _timer.Start();
        Step(0);
    }

    private void Step(double elapsed)
    {
        // round the torch, clockwise on screen
        var across = WalkAcross * Size;
        var down = WalkDown * Size;
        if (Walking)
        {
            _angle += elapsed * 0.5 * Speed;
            _stepped += elapsed * 60 * Speed;
        }

        var x = TorchX + (Math.Cos(_angle) * across);
        var y = TorchY + (Math.Sin(_angle) * down);
        var dx = -Math.Sin(_angle) * across;
        var dy = Math.Cos(_angle) * down;
        int[] walk = [0, 1, 2, 1];
        var frame = Walking ? walk[(int) (_stepped / 12) % walk.Length] : 1;
        var row = Math.Abs(dx) > Math.Abs(dy) ? (dx < 0 ? 1 : 2) : (dy > 0 ? 0 : 3);

        // drawn behind the torch while north of its foot
        var shown = y < TorchY ? _behind : _front;
        var hidden = shown == _behind ? _front : _behind;
        Place(shown, x, y, frame, row);
        shown.Opacity = 1;
        hidden.Opacity = 0;

        Light();
        Shade(shown, x, y);
    }

    private static void Place(PictureBox picture, double x, double y, int frame, int row)
    {
        picture.Viewport = new Rect(frame * FrameWidth, row * FrameHeight, FrameWidth, FrameHeight);
        picture.X = (int) Math.Round(x - (FrameWidth / 2.0));
        picture.Y = (int) Math.Round(y - FeetRow);
        picture.GroundRow = (float) Math.Round(y);
    }

    // the room's darkness, and the torch lit or out
    private void Light()
    {
        var d = Math.Clamp(Darkness, 0, 1);
        byte Mix(byte dark) => (byte) Math.Round(255 + ((dark - 255) * d));
        _lightMap.Ambient = Color.FromArgb(255, Mix(Dark.R), Mix(Dark.G), Mix(Dark.B));
        _light.Intensity = TorchLit ? 1.0f : 0.0f;
        _torchShadow.Contact = (float) Contact;
    }

    // the walker's shadows: the oval under the feet, and one straight away from the torch as far as its light reaches
    private void Shade(PictureBox picture, double x, double y)
    {
        _shadow.Viewport = picture.Viewport;
        _shadow.X = picture.X;
        _shadow.Y = picture.Y;
        _shadow.GroundRow = picture.GroundRow;
        _shadow.Contact = (float) Contact;
        _shadow.Softness = (float) Softness;
        _shadow.TipFade = (float) TipFade;
        _shadow.Casts = TorchLit && Cast(new Vector2((float) x, (float) y)) is { } cast ? [cast] : [];
    }

    private ShadowCast? Cast(Vector2 feet)
    {
        var away = feet - new Vector2(_light.GroundX, _light.GroundY);
        var distance = away.Length();
        if (distance < 4 || distance > _light.Radius) return null;

        var reach = _light.ReachAt(feet - new Vector2(0, Chest), Chest / RowsPerUnit);
        if (reach <= 0.01f) return null;

        // a light below the top of their head throws a long shadow, longer the further they are from it
        var above = _light.Elevation * RowsPerUnit;
        var tall = FrameHeight * 0.85f;
        var length = above > tall * 1.05f ? distance / (above - tall) : 0.5f + (distance / _light.Radius);
        var direction = MathF.Atan2(away.Y, away.X) * 180f / MathF.PI;
        return new ShadowCast(direction, Math.Clamp(length, 0.3f, 1.6f), (float) TorchStrength * reach);
    }

    #endregion
}
