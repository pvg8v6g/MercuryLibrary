namespace MercuryLibrary.ImageComponents;

/// <summary>
/// An Effekseer effect (.efkefc), drawn live: put it in the canvas' Sprites like any picture and it plays centred on
/// X, Y, over everything before it in the list. An .efkefc is a recipe, not a picture: it says how to spawn, move and
/// colour particles, and its textures, models and materials sit in folders next to it (Texture, Model, Materials),
/// the way effect packs for RPG Maker MZ ship them.
///
/// It's laid out the way RPG Maker MZ lays effects out, so a pack looks the way its store videos show it: Scale 1 is
/// the effect's own size on a screen ReferenceHeight pixels tall (0 uses the canvas height, as MZ does).
///
/// Play starts it from the beginning (again, if it's already playing), Stop ends it. The read-only status (IsPlaying,
/// Frame, Length, Error) is written by the draw thread without change notifications, so read it on a timer.
/// </summary>
public class EffekseerEffect : PictureBox
{
    #region Properties

    // the .efkefc file, a full path or one relative to the app
    public string EffectPath
    {
        get;
        set => SetField(ref field, value);
    } = string.Empty;

    // 1 is the effect's own size
    public float Scale
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // 1 is normal speed, 0.5 half
    public float Speed
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // turns in degrees about each axis; Z turns it flat on the screen, X and Y tilt its 3D parts
    public float RotateX
    {
        get;
        set => SetField(ref field, value);
    }

    public float RotateY
    {
        get;
        set => SetField(ref field, value);
    }

    public float RotateZ
    {
        get;
        set => SetField(ref field, value);
    }

    // flipped left to right, e.g. for an effect cast by the other side
    public bool Mirror
    {
        get;
        set => SetField(ref field, value);
    }

    // starts again each time it ends
    public bool Loop
    {
        get;
        set => SetField(ref field, value);
    }

    public bool Paused
    {
        get;
        set => SetField(ref field, value);
    }

    // the screen height the effect is sized for; 0 is the canvas height
    public float ReferenceHeight
    {
        get;
        set => SetField(ref field, value);
    }

    #endregion

    #region Status (written by the draw thread)

    public bool IsPlaying => _isPlaying;

    // frames played since it started, at 60 a second
    public int Frame => (int) _frame;

    // its longest run in frames, once loaded; effects that never end give a huge number
    public int Length => _length;

    // why the file couldn't be loaded, or null
    public string? Error => _error;

    internal volatile bool _isPlaying;
    internal double _frame;
    internal volatile int _length;
    internal volatile string? _error;

    #endregion

    #region Requests

    // bumped by Play and Stop; the draw thread acts when it changes
    internal int PlayRequest;
    internal int StopRequest;

    // plays the effect from the start
    public void Play() => Interlocked.Increment(ref PlayRequest);

    public void Stop() => Interlocked.Increment(ref StopRequest);

    #endregion
}
