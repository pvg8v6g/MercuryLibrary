using System.Numerics;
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

    /// <summary>
    /// A shape the picture only shows inside: its corners in order round the edge, in the picture's own pixels from its top
    /// left (scaled and placed with it, like its size). Used by the sprites that paint straight onto the scene, a
    /// <see cref="Waterfall"/> and a <see cref="Distortion"/> such as <see cref="HeatHaze"/>: outside the shape the scene
    /// stays as it was. None, or fewer than three corners, shows it whole.
    /// </summary>
    public IReadOnlyList<Vector2>? Clip
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>
    /// Where this picture stands on the ground, as a map row (map pixels from the top of the art a <see cref="SceneDepth"/>
    /// describes): for a character, the row of their feet plus the height of the surface they stand on lifted the same
    /// way the art is. With a SceneDepth before it in the Sprites, the picture is hidden wherever the map art over it
    /// stands nearer the camera (a lower row). Ties go to the picture. Null is never hidden this way.
    /// </summary>
    public float? GroundRow
    {
        get;
        set => SetField(ref field, value);
    }

    // a line across the picture where it meets a water's surface, in the picture's own pixels down from the top of its
    // viewport, at the front of the body (its middle). WaterlineSide says which part shows: Above for someone wading
    // (their legs are hidden), Below for a copy of them put before the Water in the sprites, so the water tints and bends
    // the legs like the rest of the floor. Null shows the whole picture
    public float? Waterline
    {
        get;
        set => SetField(ref field, value);
    }

    public WaterlineSide WaterlineSide
    {
        get;
        set => SetField(ref field, value);
    }

    // how many of the picture's pixels the cut at the waterline fades across, so it isn't a hard edge
    public float WaterlineSoftness
    {
        get;
        set => SetField(ref field, value);
    } = 2.0f;

    // the water rings the body rather than cutting it straight across: over the middle WaterlineWidth pixels the line
    // curves like the front of that ring, WaterlineCurve pixels higher at its sides than in the middle. Match them to
    // the Water's contact (its width, and its height there) so the line meets the water's rim
    public float WaterlineWidth
    {
        get;
        set => SetField(ref field, value);
    } = 20.0f;

    public float WaterlineCurve
    {
        get;
        set => SetField(ref field, value);
    } = 5.0f;

    // something lying on the floor under a Water drawn after it (a rock, shells, seaweed): when the water leaves it, it dries
    // over the style's PropDrySeconds instead of the ground's
    public bool IsProp
    {
        get;
        set => SetField(ref field, value);
    }

    // still wet from water that went down round it, for a picture drawn after the Water (a post or a rock standing in it):
    // how wet it is at WetBottom and below (0 is dry, 1 soaked), drying up to WetTop, both rows in the picture's own pixels
    // down from the top of its viewport. WetStyle is the water it was in. Work them out with Water.DryingAt
    public float Wetness
    {
        get;
        set => SetField(ref field, value);
    }

    public float WetTop
    {
        get;
        set => SetField(ref field, value);
    }

    public float WetBottom
    {
        get;
        set => SetField(ref field, value);
    }

    public WaterStyle? WetStyle
    {
        get;
        set => SetField(ref field, value);
    }

    // water standing inside the picture (a trough, a barrel, a fountain's basin): an image the same size as the picture
    // that says, pixel by pixel, between which water heights water shows there (red to green, in pixels, blue where it
    // can show at all). The art pipeline makes it from the 3D model with the picture, so the rim covers the water and
    // the floor and back wall sit under it. Null holds no water
    public string? HeldWaterPath
    {
        get;
        set => SetField(ref field, value);
    }

    // how high the water stands, in the picture's pixels above its base (the same units as the water image). Raise it
    // a little every update to watch it fill. Below the floor it's empty
    public float HeldWaterLevel
    {
        get;
        set => SetField(ref field, value);
    }

    // how the held water looks (null is a clear river's water) and how many pixels of it count as deep, so a deep
    // basin can go dark while a trough stays clear
    public WaterStyle? HeldWaterStyle
    {
        get;
        set => SetField(ref field, value);
    }

    public float HeldWaterDeep
    {
        get;
        set => SetField(ref field, value);
    } = 40.0f;

    // a light (a lamp's glow): with a LightMap in the sprites it pushes back the light map's darkness, and only its
    // glow is drawn where it is in the list. With none it's drawn like any picture
    public bool IsLight
    {
        get;
        set => SetField(ref field, value);
    }
}
