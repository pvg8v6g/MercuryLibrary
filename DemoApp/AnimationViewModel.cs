using System.Collections.ObjectModel;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Microsoft.UI.Xaml;

namespace DemoApp;

// one .efkefc found in the folder: its name for the list, and where it is
public record EffectFile(string Name, string FullPath)
{
    public override string ToString() => Name;
}

/// <summary>
/// The animation tester: lists every Effekseer effect (.efkefc) in a folder and its subfolders, and plays the one
/// picked over a backdrop, with its size, speed, turn and place on sliders.
/// </summary>
public class AnimationViewModel : PropertyChangedUpdater
{
    #region Fields

    private readonly PictureBox _backdrop = new() { ImagePath = "Graphics/under.png", Z = 0 };

    // something to aim at, the way a battler would stand under an effect
    private readonly PictureBox _target = new()
    {
        ImagePath = "Graphics/moving.png",
        Viewport = new Windows.Foundation.Rect(48, 0, 48, 48),
        ScaleX = 2,
        ScaleY = 2,
        Z = 1
    };

    private readonly EffekseerEffect _effect = new() { X = 400, Y = 300, Z = 2 };

    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };

    #endregion

    public AnimationViewModel()
    {
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
        PlaceTarget();
        Refresh();
    }

    #region Canvas

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(_backdrop);
        Sprites.Add(_target);
        Sprites.Add(_effect);
    }

    #endregion

    #region Files

    // where the effects are looked for, subfolders included
    public string FolderPath
    {
        get;
        set => SetField(ref field, value);
    } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "animations", "Dreams Circle");

    public ObservableCollection<EffectFile> Effects { get; } = [];

    public EffectFile? SelectedEffect
    {
        get;
        set
        {
            if (!SetField(ref field, value) || value is null) return;

            _effect.EffectPath = value.FullPath;
            _effect.Play();
        }
    }

    public RelayCommand RefreshCommand => new(Refresh);

    private void Refresh()
    {
        Effects.Clear();
        if (!Directory.Exists(FolderPath))
        {
            Status = $"Folder not found: {FolderPath}";
            return;
        }

        foreach (var file in Directory.EnumerateFiles(FolderPath, "*.efkefc", SearchOption.AllDirectories)
                     .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            Effects.Add(new EffectFile(Path.GetRelativePath(FolderPath, file), file));
        }

        Status = Effects.Count == 0 ? "No .efkefc files in that folder." : $"{Effects.Count} effects found.";
    }

    #endregion

    #region Playing

    public RelayCommand PlayCommand => new(() => _effect.Play());

    public RelayCommand StopCommand => new(() => _effect.Stop());

    public bool Loop
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.Loop = value;
        }
    }

    public bool Paused
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.Paused = value;
        }
    }

    public bool Mirror
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.Mirror = value;
        }
    }

    public bool ShowBackdrop
    {
        get;
        set
        {
            if (SetField(ref field, value)) _backdrop.Opacity = value ? 1.0f : 0.0f;
        }
    } = true;

    public bool ShowTarget
    {
        get;
        set
        {
            if (SetField(ref field, value)) _target.Opacity = value ? 1.0f : 0.0f;
        }
    } = true;

    #endregion

    #region Placement

    public double X
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;

            _effect.X = (int) value;
            PlaceTarget();
        }
    } = 400;

    public double Y
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;

            _effect.Y = (int) value;
            PlaceTarget();
        }
    } = 300;

    public double Scale
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.Scale = (float) value;
        }
    } = 1.0;

    public double Speed
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.Speed = (float) value;
        }
    } = 1.0;

    public double RotateX
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.RotateX = (float) value;
        }
    }

    public double RotateY
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.RotateY = (float) value;
        }
    }

    public double RotateZ
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.RotateZ = (float) value;
        }
    }

    // the screen height effects are sized for; 0 sizes them by the canvas the way RPG Maker MZ does
    public double ReferenceHeight
    {
        get;
        set
        {
            if (SetField(ref field, value)) _effect.ReferenceHeight = (float) value;
        }
    }

    public RelayCommand ResetCommand => new(() =>
    {
        Scale = 1.0;
        Speed = 1.0;
        RotateX = 0;
        RotateY = 0;
        RotateZ = 0;
        ReferenceHeight = 0;
    });

    // the target picture stands centred on the effect
    private void PlaceTarget()
    {
        _target.X = (int) X - 24;
        _target.Y = (int) Y - 24;
    }

    #endregion

    #region Status

    public string Status
    {
        get;
        set => SetField(ref field, value);
    } = string.Empty;

    private void UpdateStatus()
    {
        if (_effect.Error is { } error)
        {
            Status = error;
            return;
        }

        if (SelectedEffect is null) return;

        var length = _effect.Length is > 0 and < 100000 ? _effect.Length.ToString() : "?";
        var state = _effect.IsPlaying ? (Paused ? "paused" : "playing") : "stopped";
        Status = $"{SelectedEffect.Name}\nFrame {_effect.Frame} of {length} ({state})";
    }

    #endregion
}
