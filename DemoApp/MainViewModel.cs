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

    // a ring that bends everything under it (it's last in the list, so the picture bends too)
    private readonly Shockwave _shockwave = new() { Strength = 0, Z = 3 };

    // shimmering air over part of the background, under the picture so the picture stays sharp. Off until ticked
    private readonly HeatHaze _heatHaze = new() { X = 0, Y = 320, Width = 640, Height = 240, Strength = 0 };

    private DispatcherTimer? _waveTimer;

    // rain, snow or ash over the whole canvas, last so it falls over everything. Off until ticked
    private readonly Weather _weather = new() { Intensity = 0, Z = 4 };

    private DispatcherTimer? _weatherTimer;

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

    #region Shockwave

    public double WaveX
    {
        get;
        set => SetField(ref field, value);
    } = 400;

    public double WaveY
    {
        get;
        set => SetField(ref field, value);
    } = 300;

    public double WaveStrength
    {
        get;
        set => SetField(ref field, value);
    } = 16;

    public double WaveThickness
    {
        get;
        set => SetField(ref field, value);
    } = 32;

    public double WaveRadius
    {
        get;
        set => SetField(ref field, value);
    } = 300;

    public double WaveGlow
    {
        get;
        set => SetField(ref field, value);
    } = 0.2;

    // seconds the ring takes to spread out to the radius
    public double WaveDuration
    {
        get;
        set => SetField(ref field, value);
    } = 0.8;

    // grows the ring from the middle to the radius, weakening as it goes, the way a blast spreads out and dies
    public RelayCommand FireShockwaveCommand => new(FireShockwave);

    private void FireShockwave()
    {
        _waveTimer?.Stop();
        var started = DateTime.Now;
        _shockwave.X = (int) WaveX;
        _shockwave.Y = (int) WaveY;
        _shockwave.Thickness = (float) WaveThickness;
        _shockwave.Glow = (float) WaveGlow;

        _waveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _waveTimer.Tick += (_, _) =>
        {
            var progress = Math.Clamp((DateTime.Now - started).TotalSeconds / Math.Max(WaveDuration, 0.05), 0.0, 1.0);
            _shockwave.Radius = (float) (WaveRadius * progress);
            _shockwave.Strength = (float) (WaveStrength * (1.0 - progress));
            if (progress >= 1.0) _waveTimer?.Stop();
        };
        _waveTimer.Start();
    }

    #endregion

    #region Heat Haze

    public bool ShowHeatHaze
    {
        get;
        set
        {
            if (SetField(ref field, value)) _heatHaze.Strength = value ? (float) HazeStrength : 0;
        }
    }

    public double HazeStrength
    {
        get;
        set
        {
            if (SetField(ref field, value) && ShowHeatHaze) _heatHaze.Strength = (float) value;
        }
    } = 3;

    public double HazeScale
    {
        get;
        set
        {
            if (SetField(ref field, value)) _heatHaze.Scale = (float) value;
        }
    } = 32;

    public double HazeSpeed
    {
        get;
        set
        {
            if (SetField(ref field, value)) _heatHaze.Speed = (float) value;
        }
    } = 40;

    public double HazeWidth
    {
        get;
        set
        {
            if (SetField(ref field, value)) _heatHaze.Width = (float) value;
        }
    } = 640;

    public double HazeHeight
    {
        get;
        set
        {
            if (SetField(ref field, value)) _heatHaze.Height = (float) value;
        }
    } = 240;

    #endregion

    private void ApplyTintBlend() => _sprite.TintBlendMode = UseTintBlend ? SelectedTintBlendMode : null;

    private void OnActivated()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/under.png", X = 0, Y = 0, Z = 0 });
        Sprites.Add(_heatHaze);
        _sprite.TintColor = TintColor;
        Sprites.Add(_sprite);
        Sprites.Add(_shockwave);
        Sprites.Add(_weather);
    }

    #region Weather

    public IReadOnlyList<WeatherKind> WeatherKinds { get; } = Enum.GetValues<WeatherKind>();

    public WeatherKind SelectedWeatherKind
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;

            _weather.Kind = value;

            // each kind's own look: blue-grey rain, white snow, dark grey ash
            _weather.Color = value switch
            {
                WeatherKind.Snow => Color.FromArgb(230, 255, 255, 255),
                WeatherKind.Ash => Color.FromArgb(200, 70, 68, 66),
                _ => Color.FromArgb(170, 200, 215, 235)
            };
        }
    }

    // ticked fades the weather in, unticked fades it out, over two seconds
    public bool WeatherOn
    {
        get;
        set
        {
            if (SetField(ref field, value)) FadeWeather(value ? 1.0f : 0.0f);
        }
    }

    public double WeatherAmount
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.Amount = (float) value;
        }
    } = 6;

    public double WeatherSpeed
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.Speed = (float) value;
        }
    } = 1;

    public double WeatherWind
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.Wind = (float) value;
        }
    }

    public double WeatherSize
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.Size = (float) value;
        }
    } = 1;

    public double WeatherOvercast
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.Overcast = (float) value;
        }
    }

    public bool WeatherSplashes
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.Splashes = value;
        }
    } = true;

    public double WeatherEmbers
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.Embers = (float) value;
        }
    } = 0.15;

    // stands in for the camera moving: the weather should stay put in the world, not slide with the view
    public double WeatherScroll
    {
        get;
        set
        {
            if (SetField(ref field, value)) _weather.ScrollX = (float) value;
        }
    }

    private void FadeWeather(float to)
    {
        _weatherTimer?.Stop();
        var from = _weather.Intensity;
        var started = DateTime.Now;
        _weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _weatherTimer.Tick += (_, _) =>
        {
            var progress = (float) Math.Clamp((DateTime.Now - started).TotalSeconds / 2.0, 0.0, 1.0);
            _weather.Intensity = from + ((to - from) * progress);
            if (progress >= 1.0f) _weatherTimer?.Stop();
        };
        _weatherTimer.Start();
    }

    #endregion

    private void ApplyBlend() => _sprite.BlendMode = UseBlend ? SelectedBlendMode : null;
}
