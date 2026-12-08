using System.Collections.ObjectModel;
using MercuryLibrary.Enumerations;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace DemoApp;

public class MainViewModel : PropertyChangedUpdater
{
    private readonly PictureBox _sprite = new()
    {
        ImagePath = "Graphics/over.png",
        X = 250,
        Y = 150,
        Z = 1
    };

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnActivatedAction => OnActivated;

    public IReadOnlyList<BlendMode> BlendModes { get; } = Enum.GetValues<BlendMode>();

    public double X
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.X = (int) value;
        }
    } = 250;

    public double Y
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.Y = (int) value;
        }
    } = 150;

    public double Opacity
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.Opacity = (float) value;
        }
    } = 1.0;

    public double ScaleX
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.ScaleX = (float) value;
        }
    } = 1.0;

    public double ScaleY
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.ScaleY = (float) value;
        }
    } = 1.0;

    public double Rotate
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.Rotate = (float) value;
        }
    }

    public double Hue
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.Hue = (float) value;
        }
    }

    public double Contrast
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.Contrast = (float) value;
        }
    }

    public double Saturation
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.Saturation = (float) value;
        }
    }

    public double Brightness
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.Brightness = (float) value;
        }
    }

    public bool UseBlend
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyBlend();
        }
    }

    public BlendMode SelectedBlendMode
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyBlend();
        }
    } = BlendMode.LinearDodge;

    // the tint: a colour over the picture's own pixels, mixed in by the strength
    public Color TintColor
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.TintColor = value;
        }
    } = Color.FromArgb(255, 60, 200, 80);

    public double TintStrength
    {
        get;
        set
        {
            if (SetField(ref field, value)) _sprite.TintStrength = (float) value;
        }
    }

    public bool UseTintBlend
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyTintBlend();
        }
    }

    public BlendMode SelectedTintBlendMode
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyTintBlend();
        }
    } = BlendMode.Multiply;

    // ticked fades the tint to full, unticked back to none, over half a second the way the game fades it
    public bool FadeTintOn
    {
        get;
        set
        {
            if (SetField(ref field, value)) FadeTint(value ? 1.0 : 0.0);
        }
    }

    private void FadeTint(double to)
    {
        _fadeTimer?.Stop();
        var from = TintStrength;
        var step = 0;
        const int steps = 30;
        _fadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _fadeTimer.Tick += (_, _) =>
        {
            step++;
            TintStrength = from + ((to - from) * step / steps);
            if (step >= steps) _fadeTimer?.Stop();
        };
        _fadeTimer.Start();
    }

    private DispatcherTimer? _fadeTimer;

    private void ApplyTintBlend() => _sprite.TintBlendMode = UseTintBlend ? SelectedTintBlendMode : null;

    private void OnActivated()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/under.png", X = 0, Y = 0, Z = 0 });
        _sprite.TintColor = TintColor;
        Sprites.Add(_sprite);
    }

    private void ApplyBlend() => _sprite.BlendMode = UseBlend ? SelectedBlendMode : null;
}
