using System.Collections.ObjectModel;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace DemoApp;

/// <summary>
/// Smoke drawn from code: a burst like a smoke bomb, or a plume that keeps rising like a campfire.
/// </summary>
public class SmokeViewModel : PropertyChangedUpdater
{
    // a cloud of smoke. Nothing shows until a burst is puffed or the plume ticked
    private readonly Smoke _smoke = new() { X = 400, Y = 300, Z = 3, Age = 2 };

    private DispatcherTimer? _smokeTimer;

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/under.png" });
        Sprites.Add(_smoke);
    }

    #region Smoke

    public double SmokeX
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.X = (int) value;
        }
    } = 400;

    public double SmokeY
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Y = (int) value;
        }
    } = 300;

    public double SmokePuffs
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Puffs = (int) value;
        }
    } = 24;

    public double SmokePuffSize
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.PuffSize = (float) value;
        }
    } = 48;

    public double SmokeRadius
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Radius = (float) value;
        }
    } = 60;

    public double SmokeSquash
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Squash = (float) value;
        }
    } = 0.6;

    public double SmokeRise
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Rise = (float) value;
        }
    } = 30;

    public double SmokeDrift
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Drift = (float) value;
        }
    }

    public double SmokeDensity
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Density = (float) value;
        }
    } = 0.85;

    // a burst's whole length, or one plume puff's life, in seconds
    public double SmokeDuration
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Duration = (float) value;
        }
    } = 2;

    public double SmokeHold
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Hold = (float) value;
        }
    } = 0.45;

    public double SmokeChurn
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Churn = (float) value;
        }
    } = 0.5;

    public Color SmokeColor
    {
        get;
        set
        {
            if (SetField(ref field, value)) _smoke.Color = value;
        }
    } = Color.FromArgb(255, 200, 200, 205);

    // ticked keeps a plume rising (a campfire); unticked stops it
    public bool SmokePlume
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;

            _smoke.Looping = value;
            _smoke.Age = value ? 0 : _smoke.Duration;
            if (value) PlaySmoke();
        }
    }

    // a new burst with a new shape each time (a smoke bomb); turns the plume off
    public RelayCommand PuffSmokeCommand => new(PuffSmoke);

    private void PuffSmoke()
    {
        if (SmokePlume) SmokePlume = false;

        _smoke.Seed = Random.Shared.Next();
        _smoke.Age = 0;
        PlaySmoke();
    }

    // moves its age along with the clock; a burst stops once it has cleared, a plume runs until it's unticked
    private void PlaySmoke()
    {
        _smokeTimer?.Stop();
        var last = DateTime.Now;
        _smokeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16.67) };
        _smokeTimer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            _smoke.Age += (float) (now - last).TotalSeconds;
            last = now;
            if (!_smoke.Looping && _smoke.Age >= _smoke.Duration) _smokeTimer?.Stop();
        };
        _smokeTimer.Start();
    }

    #endregion
}
