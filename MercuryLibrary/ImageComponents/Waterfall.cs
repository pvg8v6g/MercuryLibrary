using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.Foundation;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// A waterfall drawn from code, coming down over whatever was drawn before it in the Sprites (a rock wall). Put it after
/// the ground the wall is part of. X and Y are its top left corner on the canvas (the lip, where the river above goes
/// over), Width and Height its size in map pixels, and ScaleX how big a map pixel is on the canvas, like a Water.
///
/// The sheet shows the wet rock through it, bent by the water, with streaks of light running down, a glassy lip where it
/// curls over the edge, ragged sides and thin places that break up toward the bottom, and a foot that fades into the
/// water below. Give it the Water below as ChopInto and that water heaves in real waves where it lands. Put Mist in the Sprites
/// over the characters for the spray rising off the foot.
/// </summary>
public class Waterfall : PictureBox
{
    #region Constants

    private const string ShaderResource = "MercuryLibrary.Shaders.Waterfall.bin";

    #endregion

    #region Fields

    private static byte[]? _shaderCode;
    private PixelShaderEffect? _effect;

    #endregion

    #region Properties

    // its size in map pixels: as wide as the river going over, as tall as the drop
    public float Width
    {
        get;
        set => SetField(ref field, value);
    }

    public float Height
    {
        get;
        set => SetField(ref field, value);
    }

    // how fast the water comes down, map pixels a second
    public float Speed
    {
        get;
        set => SetField(ref field, value);
    } = 150.0f;

    // how tall the smooth, glassy curl over the edge is, map pixels
    public float Lip
    {
        get;
        set => SetField(ref field, value);
    } = 12.0f;

    // how bright the line is where the water rolls over the edge (it feathers up into the river and down the falls)
    public float LipBrightness
    {
        get;
        set => SetField(ref field, value);
    } = 0.6f;

    // how far up the river above the edge the water is drawn running into the falls, smoother and faster as it nears
    // the edge, map pixels
    public float Approach
    {
        get;
        set => SetField(ref field, value);
    } = 14.0f;

    // how tall the foot is, where the sheet fades into the water below, map pixels. Let the falls reach this far into
    // the water below, so it meets the water
    public float Foot
    {
        get;
        set => SetField(ref field, value);
    } = 28.0f;

    // the rock seen through the sheet is multiplied by this (wet and tinted), and the streaks of light add StreakColor
    public Vector3 SheetColor
    {
        get;
        set => SetField(ref field, value);
    } = new(0.52f, 0.66f, 0.70f);

    public Vector3 StreakColor
    {
        get;
        set => SetField(ref field, value);
    } = new(0.50f, 0.58f, 0.58f);

    // 0 to 1, how much water comes over (a trickle to a torrent, or turning it off and on when a sluice opens). A full
    // falls is one sheet; less splits it into ribbons pouring over the low points of the edge, narrowing as they fall
    // but always reaching the bottom. Each ribbon stays solid: less water covers less, it isn't fainter
    public float Strength
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // the water it comes down into: the falling water keeps shoving its surface where it lands, across the falls' width,
    // so it heaves in real waves that spread out and calm as they cross it, harder the more water comes over
    public Water? ChopInto
    {
        get;
        set
        {
            if (ReferenceEquals(field, value)) return;
            field?.RemoveChop(this);
            SetField(ref field, value);
        }
    }

    // how wide the mist rises from, times the falls' width
    public float MistSpread
    {
        get;
        set => SetField(ref field, value);
    } = 1.1f;

    // moves where the mist rises from up (negative) or down from where the sheet meets the water, map pixels
    public float MistOffsetY
    {
        get;
        set => SetField(ref field, value);
    } = 20.0f;

    // spray billowing up off the foot like smoke, from all along it. Put it in the Sprites over the characters; it
    // follows the falls and plays on the canvas clock. Set its look on it: Density, Color, Puffs, PuffSize, Rise (how
    // high it climbs), Duration (a puff's life: shorter is faster), Drift, Churn. The defaults are the look approved for
    // a falls about 200 map pixels wide and tall: a faint white veil of many slow puffs
    public Smoke Mist => field ??= new Smoke
    {
        Looping = true,
        Color = Color.FromArgb(255, 249, 255, 255),
        Density = 0.1f,
        Puffs = 114,
        PuffSize = 148.0f,
        Radius = 16.0f,
        Squash = 0.5f,
        Rise = 75.0f,
        Duration = 8.0f,
        Hold = 0.3f,
        Churn = 0.4f,
        Seed = 7
    };

    #endregion

    #region Drawing

    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, double seconds)
    {
        var strength = Math.Clamp(Strength, 0.0f, 1.0f);
        var scale = ScaleX <= 0 ? 1.0f : ScaleX;
        var wide = Width * scale;
        var tall = Height * scale;
        PlaceMist(wide, tall, scale, strength, seconds);
        PlaceChop(wide, tall, scale, strength);
        if (strength <= 0 || Width <= 0 || Height <= 0) return;

        // a little to each side, for the sheet spreading as it falls
        var screen = new Rect(0, 0, scene.Size.Width, scene.Size.Height);
        var area = new Rect(X - (8 * scale), Y - (Approach * scale), wide + (16 * scale), tall + (Approach * scale));
        area.Intersect(screen);
        if (area.IsEmpty || area.Width < 1 || area.Height < 1) return;

        var dpiScale = scene.Dpi / 96.0f;
        var pixelScale = scale * dpiScale;
        using var border = new BorderEffect { Source = scene, ExtendX = CanvasEdgeBehavior.Clamp, ExtendY = CanvasEdgeBehavior.Clamp };
        var effect = _effect ??= new PixelShaderEffect(ShaderCode());
        effect.Source1 = border;
        effect.Source1Mapping = SamplerCoordinateMapping.Offset;
        effect.Source1Interpolation = CanvasImageInterpolation.Linear;
        effect.MaxSamplerOffset = (int) MathF.Ceiling(2.4f * pixelScale) + 2;

        var p = effect.Properties;
        p["Time"] = (float) (seconds % 3000.0);
        p["Origin"] = new Vector2(X * dpiScale, Y * dpiScale);
        p["PixelScale"] = pixelScale;
        p["Size"] = new Vector2(Width, Height);
        p["Speed"] = Speed;
        p["Lip"] = Math.Max(Lip, 0.5f);
        p["Foot"] = Math.Max(Foot, 0.5f);
        p["Approach"] = Math.Max(Approach, 0.0f);
        p["LipBrightness"] = Math.Max(LipBrightness, 0.0f);
        p["SheetColor"] = SheetColor;
        p["StreakColor"] = StreakColor;
        p["Strength"] = strength;
        // each falls its own pattern
        p["Seed"] = (float) ((RuntimeHelpers.GetHashCode(this) % 997) * 1.37);

        try
        {
            using var patch = new CanvasRenderTarget(sender, (float) area.Width, (float) area.Height, scene.Dpi);
            using (var ds = patch.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(0, 0, 0, 0));
                ds.DrawImage(effect, new Vector2((float) -area.X, (float) -area.Y));
            }

            using var sceneDs = scene.CreateDrawingSession();
            sceneDs.Blend = CanvasBlend.Copy;
            sceneDs.DrawImage(patch, new Vector2((float) area.X, (float) area.Y));
        }
        finally
        {
            effect.Source1 = null;
        }
    }

    // the mist rises from all along the foot, where the sheet meets the water
    private void PlaceMist(float wide, float tall, float scale, float strength, double seconds)
    {
        var mist = Mist;
        mist.X = (int) MathF.Round(X + (wide / 2.0f));
        mist.Y = (int) MathF.Round(Y + tall - (Foot * scale * 0.5f) + (MistOffsetY * scale));
        mist.SourceWidth = wide * Math.Max(MistSpread, 0.0f);
        mist.Age = (float) (seconds % 100000.0);
        mist.Opacity = strength;
    }

    // the water below turns choppy where the falls lands, in its own map pixels
    private void PlaceChop(float wide, float tall, float scale, float strength)
    {
        var water = ChopInto;
        if (water is null) return;
        if (strength <= 0 || water.ScaleX <= 0 || water.ScaleY <= 0)
        {
            water.RemoveChop(this);
            return;
        }

        var x = (X + (wide / 2.0f) - water.X) / water.ScaleX;
        var y = (Y + tall - (Foot * scale * 0.5f) - water.Y) / water.ScaleY;
        water.SetChop(this, x, y, wide / water.ScaleX, strength);
    }

    private static byte[] ShaderCode()
    {
        if (_shaderCode is not null) return _shaderCode;

        using var stream = typeof(Waterfall).Assembly.GetManifestResourceStream(ShaderResource)
                           ?? throw new InvalidOperationException($"The waterfall shader {ShaderResource} isn't in the library.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return _shaderCode = memory.ToArray();
    }

    #endregion
}
