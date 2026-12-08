using System.Collections.ObjectModel;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace DemoApp;

/// <summary>
/// Weather and fog over the whole canvas. The fog is under the weather, so rain and snow fall through it.
/// </summary>
public class WeatherViewModel : PropertyChangedUpdater
{
    // fog drifting, under the weather. Off until ticked
    private readonly Fog _fog = new() { Intensity = 0, Z = 3 };

    private DispatcherTimer? _fogTimer;

    // rain, snow or ash over the whole canvas, over the fog. Off until ticked
    private readonly Weather _weather = new() { Intensity = 0, Z = 4 };

    private DispatcherTimer? _weatherTimer;

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/under.png" });
        Sprites.Add(_fog);
        Sprites.Add(_weather);
    }

    #region Fog

    // ticked fades the fog in, unticked fades it out, over two seconds
    public bool FogOn
    {
        get;
        set
        {
            if (SetField(ref field, value)) FadeFog(value ? 1.0f : 0.0f);
        }
    }

    public double FogDensity
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.Density = (float) value;
        }
    } = 0.5;

    public double FogScale
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.Scale = (float) value;
        }
    } = 480;

    public double FogWindX
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.WindX = (float) value;
        }
    } = 12;

    public double FogWindY
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.WindY = (float) value;
        }
    } = 3;

    public double FogPatchiness
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.Patchiness = (float) value;
        }
    } = 0.5;

    // ticked keeps it to the area below (X, Y, Width, Height) with soft edges, unticked covers the whole canvas
    public bool FogInArea
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyFogArea();
        }
    }

    // the area's top-left corner and size, in pixels on the canvas
    public double FogX
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyFogArea();
        }
    } = 200;

    public double FogY
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyFogArea();
        }
    } = 250;

    public double FogWidth
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyFogArea();
        }
    } = 600;

    public double FogHeight
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyFogArea();
        }
    } = 280;

    // an area is X, Y, Width and Height; a Width and Height of 0 is the whole canvas
    private void ApplyFogArea()
    {
        _fog.X = FogInArea ? (int) FogX : 0;
        _fog.Y = FogInArea ? (int) FogY : 0;
        _fog.Width = FogInArea ? (float) FogWidth : 0;
        _fog.Height = FogInArea ? (float) FogHeight : 0;
    }

    public double FogFeather
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.Feather = (float) value;
        }
    } = 48;

    // stands in for the camera moving: the fog should stay put in the world, not slide with the view
    public double FogScroll
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.ScrollX = (float) value;
        }
    }

    public Color FogColor
    {
        get;
        set
        {
            if (SetField(ref field, value)) _fog.Color = value;
        }
    } = Color.FromArgb(255, 220, 225, 232);

    private void FadeFog(float to)
    {
        _fogTimer?.Stop();
        var from = _fog.Intensity;
        var started = DateTime.Now;
        _fogTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _fogTimer.Tick += (_, _) =>
        {
            var progress = (float) Math.Clamp((DateTime.Now - started).TotalSeconds / 2.0, 0.0, 1.0);
            _fog.Intensity = from + ((to - from) * progress);
            if (progress >= 1.0f) _fogTimer?.Stop();
        };
        _fogTimer.Start();
    }

    #endregion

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
}
