namespace MercuryLibrary.ImageComponents;

/// <summary>
/// An Effekseer effect (.efkefc), drawn live: put it in the canvas' Sprites like any picture and it plays centred on
/// X, Y, over everything before it in the list. An .efkefc is a recipe, not a picture: it says how to spawn, move and
/// colour particles, and its textures, models and materials sit in folders next to it (Texture, Model, Materials),
/// the way effect packs ship them.
///
/// An effect grows with the height of the screen it's made for: Scale 1 is the effect's own size on a screen
/// ReferenceHeight pixels tall (0 uses the canvas height).
///
/// Play starts it from the beginning (again, if it's already playing), Stop ends it. The read-only status (IsPlaying,
/// Frame, Length, Error) is written by the draw thread without change notifications, so read it on a timer.
///
/// An effect with a Source plays nothing of its own: it draws the Source's playing effect again, at its own X, Y and
/// place in the Sprites list, with its own HiddenParts and ShownParts. That splits one effect across the scene, such as
/// a magic circle on the floor drawn under the characters while the sparks rising from it are drawn over them.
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

    // turns in degrees about each axis; Z turns it flat on the screen (clockwise), X and Y tilt its 3D parts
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

    // what happens to the parts made to cover the whole screen, such as a dim behind the effect or a full-screen flash
    public EffekseerScreenParts ScreenParts
    {
        get;
        set => SetField(ref field, value);
    }

    // the parts left out of the drawing, by number (EffekseerPart.Read lists them), e.g. one flash far bigger than
    // the rest of the effect. Numbers the effect doesn't have are ignored
    public IReadOnlyList<int> HiddenParts
    {
        get;
        set => SetField(ref field, value);
    } = [];

    // the only parts drawn, by number, or null for all of them. Hidden parts stay hidden either way
    public IReadOnlyList<int>? ShownParts
    {
        get;
        set => SetField(ref field, value);
    }

    // another effect whose playing effect this one draws, instead of playing one of its own (see the summary). Its
    // EffectPath, Play, Stop, speed, turn and looping are the Source's; X, Y, ReferenceHeight, Mirror, ScreenParts,
    // HiddenParts and ShownParts are its own. Nothing is drawn until the Source has started
    public EffekseerEffect? Source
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

    // how many of its parts are made to cover the whole screen, once loaded (see ScreenParts)
    public int ScreenPartCount => _screenPartCount;

    // how many drawn parts it has, once loaded (see HiddenParts)
    public int PartCount => _partCount;

    internal volatile bool _isPlaying;
    internal double _frame;
    internal volatile int _length;
    internal volatile int _screenPartCount;
    internal volatile int _partCount;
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
