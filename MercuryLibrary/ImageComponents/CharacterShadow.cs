using System.Numerics;
using MercuryLibrary.CanvasComponents;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI;
using Windows.Foundation;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// The shadows a character throws on the ground, drawn from the character's own picture with nothing to paint. Put it in
/// the canvas' Sprites just before the character, with the same <see cref="PictureBox.ImagePath"/>,
/// <see cref="PictureBox.Viewport"/>, X, Y, ScaleX and ScaleY as the character, so it stands where they stand.
///
/// It draws two kinds of shadow, both meeting the character at the feet (<see cref="FeetRow"/>):
/// <list type="bullet">
/// <item>A contact shadow: a soft dark oval right under the feet (<see cref="Contact"/>), so they never float.</item>
/// <item>Cast shadows (<see cref="Casts"/>): the character's silhouette laid on the ground away from a light, the sun or the
/// moon. Each has a direction on screen, a length (as a share of the character's height) and a darkness. It fades
/// toward its tip and is softened a little (<see cref="Softness"/>).</item>
/// </list>
/// With a <see cref="SceneDepth"/> before it and a <see cref="PictureBox.GroundRow"/>, it's hidden wherever the map art
/// stands nearer the camera, the same as the character. <see cref="PictureBox.Opacity"/> fades all of it.
/// </summary>
public class CharacterShadow : PictureBox
{
    #region Constants

    private const string ShaderResource = "MercuryLibrary.Shaders.ShadowOcclusion.bin";

    #endregion

    #region Fields

    private static byte[]? _occlusionShader;

    #endregion

    #region Properties

    /// <summary>
    /// How dark the oval under the feet is, 0 (none) to 1.
    /// </summary>
    public float Contact
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>
    /// The oval's width and height in the picture's own pixels (before ScaleX/ScaleY).
    /// </summary>
    public float ContactWidth
    {
        get;
        set => SetField(ref field, value);
    } = 24.0f;

    public float ContactHeight
    {
        get;
        set => SetField(ref field, value);
    } = 8.0f;

    /// <summary>
    /// The row of the viewport where the feet meet the ground, in the picture's own pixels from its top. Null is the
    /// bottom row.
    /// </summary>
    public float? FeetRow
    {
        get;
        set => SetField(ref field, value);
    }

    /// <summary>
    /// The silhouettes laid on the ground, swapped whole. Empty throws only the contact shadow.
    /// </summary>
    public IReadOnlyList<ShadowCast> Casts
    {
        get;
        set => SetField(ref field, value);
    } = [];

    /// <summary>
    /// The colour of the shadow at full darkness: near black, a little blue reads as sky light.
    /// </summary>
    public Color Color
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 8, 10, 20);

    /// <summary>
    /// How far the silhouettes are blurred, in screen pixels.
    /// </summary>
    public float Softness
    {
        get;
        set => SetField(ref field, value);
    } = 1.5f;

    /// <summary>
    /// How dark a cast shadow still is at its tip, as a share of how dark it is at the feet.
    /// </summary>
    public float TipFade
    {
        get;
        set => SetField(ref field, value);
    } = 0.35f;

    #endregion

    #region Methods

    // draws the shadows over the scene. bitmap is the character's picture, groundRows the scene's ground rows when a
    // SceneDepth came before it
    internal void Draw(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, CanvasBitmap bitmap, ICanvasImage? groundRows)
    {
        if (Opacity <= 0.0f) return;

        var casts = Casts.Where(x => x.Opacity > 0.0f).ToArray();
        if (casts.Length == 0 && Contact <= 0.0f) return;

        var viewport = Viewport ?? new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height);
        var vw = (float) viewport.Width;
        var vh = (float) viewport.Height;
        var sx = ScaleX <= 0 ? 1.0f : ScaleX;
        var sy = ScaleY <= 0 ? 1.0f : ScaleY;

        // the picture scales about its middle, so its top left on screen moves by half of what it grows
        var top = new Vector2(X + (vw / 2.0f * (1.0f - sx)), Y + (vh / 2.0f * (1.0f - sy)));
        var feetRow = FeetRow ?? (vh - 1.0f);
        var anchor = new Vector2(vw * sx / 2.0f, feetRow * sy);
        var feet = top + anchor;

        // where everything lands on screen, to size the box it's drawn in
        var matrices = casts.Select(x => Shear(x, sx, sy, anchor)).ToArray();
        var corners = new[] { Vector2.Zero, new Vector2(vw, 0), new Vector2(0, vh), new Vector2(vw, vh) };
        var min = feet - new Vector2(ContactWidth * sx / 2.0f, ContactHeight * sy / 2.0f);
        var max = feet + new Vector2(ContactWidth * sx / 2.0f, ContactHeight * sy / 2.0f);
        foreach (var matrix in matrices)
        {
            foreach (var corner in corners)
            {
                var p = Vector2.Transform(corner, matrix) + feet;
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
        }

        var pad = (Softness * 3.0f) + 2.0f + (ContactHeight * sy);
        var left = MathF.Floor(Math.Max(min.X - pad, 0.0f));
        var upper = MathF.Floor(Math.Max(min.Y - pad, 0.0f));
        var right = MathF.Ceiling(Math.Min(max.X + pad, (float) scene.Size.Width));
        var lower = MathF.Ceiling(Math.Min(max.Y + pad, (float) scene.Size.Height));
        if (right - left < 1.0f || lower - upper < 1.0f) return;

        var origin = new Vector2(left, upper);
        var disposables = new List<IDisposable>();
        try
        {
            using var layer = new CanvasRenderTarget(sender, right - left, lower - upper, scene.Dpi);
            using (var ds = layer.CreateDrawingSession())
            {
                ds.Clear(Colors.Transparent);
                var local = feet - origin;

                if (casts.Length > 0)
                {
                    var cropped = new CanvasRenderTarget(sender, vw, vh, bitmap.Dpi);
                    disposables.Add(cropped);
                    using (var cs = cropped.CreateDrawingSession())
                    {
                        cs.Clear(Colors.Transparent);
                        cs.DrawImage(bitmap, new Rect(0, 0, vw, vh), viewport);
                    }

                    for (var i = 0; i < casts.Length; i++) DrawCast(ds, sender, cropped, casts[i], matrices[i], local, vw, sy, disposables);
                }

                if (Contact > 0.0f) DrawContact(ds, sender, local, sx, sy);
            }

            ICanvasImage image = layer;
            if (Softness > 0.0f)
            {
                var blur = new GaussianBlurEffect { Source = image, BlurAmount = Softness, BorderMode = EffectBorderMode.Soft };
                disposables.Add(blur);
                image = blur;
            }

            if (groundRows is not null && GroundRow is { } groundRow) image = Occlude(image, groundRows, origin, groundRow, feet.Y - origin.Y, sy, disposables);

            using var onto = scene.CreateDrawingSession();
            onto.DrawImage(image, origin, new Rect(0, 0, right - left, lower - upper), Math.Clamp(Opacity, 0.0f, 1.0f));
        }
        finally
        {
            for (var i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
        }
    }

    #endregion

    #region Private Methods

    // hidden where the art stands in front of it: a shadow lies flat, so each pixel is judged by the ground it lies on,
    // not only by the feet (see Shaders\ShadowOcclusion.hlsl)
    private static ICanvasImage Occlude(ICanvasImage image, ICanvasImage groundRows, Vector2 origin, float groundRow, float feetY, float scaleY,
        List<IDisposable> disposables)
    {
        var under = new Transform2DEffect
        {
            Source = groundRows,
            TransformMatrix = Matrix3x2.CreateTranslation(-origin),
            InterpolationMode = CanvasImageInterpolation.NearestNeighbor,
            BufferPrecision = CanvasBufferPrecision.Precision32Float
        };
        disposables.Add(under);
        var effect = new PixelShaderEffect(_occlusionShader ??= ShaderCode())
        {
            Source1 = image,
            Source2 = under,
            BufferPrecision = CanvasBufferPrecision.Precision32Float
        };
        disposables.Add(effect);
        effect.Properties["GroundRow"] = groundRow;
        effect.Properties["FeetY"] = feetY;
        effect.Properties["RowsPerPixel"] = 1.0f / scaleY;
        return effect;
    }

    private static byte[] ShaderCode()
    {
        using var stream = typeof(CharacterShadow).Assembly.GetManifestResourceStream(ShaderResource)
                           ?? throw new InvalidOperationException("The shadow occlusion shader isn't in the library.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    // the picture's pixels laid on the ground away from the light, relative to the feet, scaled like the character. The
    // picture's width stays across the screen, so the feet stay under the character and the walk shows in the shadow; each
    // pixel goes out along the direction by its height above the feet times the length. Thrown sideways this would be a
    // line, so DrawCast thickens it by the body's depth
    private static Matrix3x2 Shear(ShadowCast cast, float sx, float sy, Vector2 anchor)
    {
        var angle = cast.Direction * MathF.PI / 180.0f;
        var dx = MathF.Cos(angle);
        var dy = MathF.Sin(angle);
        var length = Math.Max(cast.Length, 0.0f);

        // a pixel u across and h above the feet (h being -y) goes to (u + h * length * dx, h * length * dy)
        var laid = new Matrix3x2(1.0f, 0.0f, -length * dx, -length * dy, 0.0f, 0.0f);
        return Matrix3x2.CreateScale(sx, sy) * Matrix3x2.CreateTranslation(-anchor) * laid;
    }

    // how thick a shadow thrown sideways is (screen pixels): the body's depth, as deep as the oval under the feet, and
    // none for a shadow falling straight up or down the screen, which has the picture's height to show
    private float Depth(ShadowCast cast, float sy)
    {
        var dy = MathF.Sin(cast.Direction * MathF.PI / 180.0f);
        return ContactHeight * sy * (1.0f - MathF.Abs(dy));
    }

    // one silhouette: the picture made the shadow's colour, laid on the ground, darkest at the feet and fading to its tip
    private void DrawCast(CanvasDrawingSession ds, ICanvasResourceCreator sender, CanvasRenderTarget cropped, ShadowCast cast,
        Matrix3x2 matrix, Vector2 feet, float width, float sy, List<IDisposable> disposables)
    {
        var flat = new ColorMatrixEffect
        {
            Source = cropped,
            ColorMatrix = new Matrix5x4
            {
                M44 = Math.Clamp(cast.Opacity, 0.0f, 1.0f),
                M51 = Color.R / 255.0f,
                M52 = Color.G / 255.0f,
                M53 = Color.B / 255.0f
            }
        };
        disposables.Add(flat);

        var laid = new Transform2DEffect
        {
            Source = flat,
            TransformMatrix = matrix * Matrix3x2.CreateTranslation(feet),
            InterpolationMode = CanvasImageInterpolation.Linear
        };
        disposables.Add(laid);

        // thickened evenly up and down by the body's depth, so a shadow thrown sideways isn't a line and never tips
        ICanvasImage ground = laid;
        var depth = (int) MathF.Round(Depth(cast, sy) / 2.0f);
        if (depth > 0)
        {
            var thick = new MorphologyEffect { Source = laid, Mode = MorphologyEffectMode.Dilate, Width = 1, Height = Math.Min(1 + (depth * 2), 99) };
            disposables.Add(thick);
            ground = thick;
        }

        // the tip is where the top of the picture lands
        var tip = Vector2.Transform(new Vector2(width / 2.0f, 0.0f), matrix) + feet;
        if (Vector2.Distance(tip, feet) < 1.0f)
        {
            ds.DrawImage(ground);
            return;
        }

        var fade = new CanvasLinearGradientBrush(sender, Color.FromArgb(255, 255, 255, 255),
            Color.FromArgb((byte) Math.Round(Math.Clamp(TipFade, 0.0f, 1.0f) * 255.0f), 255, 255, 255))
        {
            StartPoint = feet,
            EndPoint = tip
        };
        disposables.Add(fade);
        var mask = new CanvasCommandList(sender);
        disposables.Add(mask);
        using (var ms = mask.CreateDrawingSession())
        {
            ms.FillRectangle(new Rect(-4096, -4096, 8192, 8192), fade);
        }

        var faded = new AlphaMaskEffect { Source = ground, AlphaMask = mask };
        disposables.Add(faded);
        ds.DrawImage(faded);
    }

    // the oval under the feet, darkest in the middle
    private void DrawContact(CanvasDrawingSession ds, ICanvasResourceCreator sender, Vector2 feet, float sx, float sy)
    {
        var a = Math.Clamp(Contact, 0.0f, 1.0f);
        Color Shade(float share) => Color.FromArgb((byte) Math.Round(a * share * 255.0f), Color.R, Color.G, Color.B);

        using var brush = new CanvasRadialGradientBrush(sender,
        [
            new CanvasGradientStop { Position = 0.0f, Color = Shade(1.0f) },
            new CanvasGradientStop { Position = 0.55f, Color = Shade(0.75f) },
            new CanvasGradientStop { Position = 1.0f, Color = Shade(0.0f) }
        ])
        {
            Center = feet,
            RadiusX = ContactWidth * sx / 2.0f,
            RadiusY = ContactHeight * sy / 2.0f
        };
        ds.FillEllipse(feet, ContactWidth * sx / 2.0f, ContactHeight * sy / 2.0f, brush);
    }

    #endregion
}

/// <summary>
/// One silhouette a <see cref="CharacterShadow"/> lays on the ground. Direction is the way it falls on screen in degrees
/// (0 east, 90 south, 180 west, 270 north: away from what lights it). Length is how far its tip reaches, as a share of
/// the character's height (0.3 is short, from a high sun; 1.5 is long, from a low one). Opacity is how dark it is at the
/// feet, 0 to 1.
/// </summary>
public readonly record struct ShadowCast(float Direction, float Length, float Opacity);
