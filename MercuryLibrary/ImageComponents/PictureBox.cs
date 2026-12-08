using Windows.Foundation;
using Windows.UI;
using MercuryLibrary.Enumerations;
using MercuryLibrary.WinUI3Components;

namespace MercuryLibrary.ImageComponents;

public class PictureBox : PropertyChangedUpdater
{
    public string ImagePath
    {
        get;
        set => SetField(ref field, value);
    } = string.Empty;

    public int X
    {
        get;
        set => SetField(ref field, value);
    }

    public int Y
    {
        get;
        set => SetField(ref field, value);
    }

    public int Z
    {
        get;
        set => SetField(ref field, value);
    }

    public BlendMode? BlendMode
    {
        get;
        set => SetField(ref field, value);
    }

    public float Opacity
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    public float ScaleX
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    public float ScaleY
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    public float Rotate
    {
        get;
        set => SetField(ref field, value);
    }

    public float Hue
    {
        get;
        set => SetField(ref field, value);
    }

    public float Contrast
    {
        get;
        set => SetField(ref field, value);
    }

    public float Saturation
    {
        get;
        set => SetField(ref field, value);
    }

    public float Brightness
    {
        get;
        set => SetField(ref field, value);
    }

    public Rect? Viewport
    {
        get;
        set => SetField(ref field, value);
    }

    // a colour laid over the picture's own pixels (never the empty space around them). The alpha is ignored, the
    // strength says how much shows: 0 is the picture as it is, 1 is the full tint
    public Color TintColor
    {
        get;
        set => SetField(ref field, value);
    }

    public float TintStrength
    {
        get;
        set => SetField(ref field, value);
    }

    // how the tint mixes with the picture. None lays the colour flat over it (a silhouette at full strength),
    // multiply, overlay, color and the rest keep the picture's shading
    public BlendMode? TintBlendMode
    {
        get;
        set => SetField(ref field, value);
    }

    // a greyscale image that cuts the picture: white shows it, black or transparent hides it, grey half shows it.
    // Lets one picture show only in part of the map (foam along a shore, ripples in the shallows)
    public string? MaskPath
    {
        get;
        set => SetField(ref field, value);
    }

    // the part of the mask laid over the picture's viewport, in the mask's own size (it's stretched to fit).
    // Parts outside the mask image are hidden. With no area the whole mask is stretched over the picture
    public Rect? MaskViewport
    {
        get;
        set => SetField(ref field, value);
    }

    // a light (a lamp's glow): with a LightMap in the sprites it pushes back the light map's darkness, and only its
    // glow is drawn where it is in the list. With none it's drawn like any picture
    public bool IsLight
    {
        get;
        set => SetField(ref field, value);
    }
}
