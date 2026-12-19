using System.Collections.ObjectModel;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace DemoApp;

/// <summary>
/// Things that bend the picture under them: a shockwave ring and shimmering heat haze. The haze is under the picture, so the picture stays sharp; the shockwave is over it, so it bends too.
/// </summary>
public class DistortionsViewModel : PropertyChangedUpdater
{
    // a ring that bends everything under it (it's last in the list, so the picture bends too)
    private readonly Shockwave _shockwave = new() { Strength = 0, Z = 3 };

    // shimmering air over part of the background, under the picture so the picture stays sharp. Off until ticked
    private readonly HeatHaze _heatHaze = new() { X = 0, Y = 320, Width = 640, Height = 240, Strength = 0 };

    private DispatcherTimer? _waveTimer;

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/under.png" });
        Sprites.Add(_heatHaze);
        Sprites.Add(new PictureBox { ImagePath = "Graphics/over.png", X = 250, Y = 150 });
        Sprites.Add(_shockwave);
    }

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

    // the haze kept inside a shape: a diamond across its strip
    public bool HazeShaped
    {
        get;
        set
        {
            if (SetField(ref field, value)) _heatHaze.Clip = value ? [new(320, 0), new(640, 120), new(320, 240), new(0, 120)] : null;
        }
    }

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
}
