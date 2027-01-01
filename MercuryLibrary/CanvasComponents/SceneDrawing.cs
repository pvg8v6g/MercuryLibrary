using System.Numerics;
using MercuryLibrary.ImageComponents;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI;
using Windows.Foundation;

namespace MercuryLibrary.CanvasComponents;

/// <summary>
/// Draws the pictures that draw themselves from code (Water, Waterfall, WaterSpray, Fog, Smoke, Lightning and PointLight) onto any
/// render target, exactly as GameCanvasView draws them. Use it to draw a scene off screen, such as saving a map as an
/// image: draw the images yourself, and hand every other picture to Draw in the same order.
/// </summary>
public static class SceneDrawing
{
    #region Methods

    // draws the picture onto the scene over everything drawn on it so far, at the given time on the canvas clock.
    // False when it isn't one of the pictures drawn from code (an image, to be drawn by the caller)
    // For a Water, props can be a target the size of the scene with the props lying on its floor drawn on it (IsProp), so
    // they dry sooner than the ground
    public static bool Draw(PictureBox sprite, ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, double seconds, CanvasRenderTarget? props = null)
    {
        switch (sprite)
        {
            // water covers the floor drawn before it
            case Water water:
                water.Draw(sender, scene, seconds, props);
                return true;

            // a waterfall comes down over the wall drawn before it
            case Waterfall waterfall:
                Clipped(sender, scene, waterfall, () => waterfall.Draw(sender, scene, seconds));
                return true;

            // the drops splashes throw up, over everything before it
            case WaterSpray spray:
                spray.Draw(scene, seconds);
                return true;

            // lightning adds its light onto the scene
            case Lightning lightning:
                lightning.Draw(sender, scene);
                return true;

            // fog drifts over the scene
            case Fog fog:
                fog.Draw(sender, scene, seconds);
                return true;

            // smoke draws its puffs over the scene
            case Smoke smoke:
                smoke.Draw(sender, scene);
                return true;

            // a character's shadows need the character's picture: only the canvas draws them
            case CharacterShadow:
                return true;

            // the shadows the art throws from the sun, laid over the art
            case SunShadow sunShadow:
                sunShadow.Draw(sender, scene);
                return true;

            // a light made from code, added onto the scene (with no light map to push back)
            case PointLight light:
                light.Draw(sender, scene, seconds);
                return true;

            default:
                return false;
        }
    }

    // lets a sprite with a Clip shape draw, then puts the scene from before back outside the shape
    internal static void Clipped(ICanvasResourceCreatorWithDpi sender, CanvasRenderTarget scene, PictureBox sprite, Action draw)
    {
        if (sprite.Clip is not { Count: >= 3 } clip)
        {
            draw();
            return;
        }

        var size = scene.Size;
        using var before = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, scene.Dpi);
        using (var ds = before.CreateDrawingSession())
        {
            ds.Blend = CanvasBlend.Copy;
            ds.DrawImage(scene);
        }

        draw();

        // the shape on the canvas, and the rest of the canvas round it
        var scaleX = sprite.ScaleX <= 0 ? 1.0f : sprite.ScaleX;
        var scaleY = sprite.ScaleY <= 0 ? 1.0f : sprite.ScaleY;
        var corners = clip.Select(p => new Vector2(sprite.X + (p.X * scaleX), sprite.Y + (p.Y * scaleY))).ToArray();
        using var shape = CanvasGeometry.CreatePolygon(sender, corners);
        using var screen = CanvasGeometry.CreateRectangle(sender, 0, 0, (float) size.Width, (float) size.Height);
        using var outside = screen.CombineWith(shape, Matrix3x2.Identity, CanvasGeometryCombine.Exclude);
        using var inMask = Mask(sender, size, scene.Dpi, shape);
        using var outMask = Mask(sender, size, scene.Dpi, outside);

        // inside the shape what the sprite drew, outside it the scene from before (premultiplied, so the two add up)
        using var after = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, scene.Dpi);
        using (var ds = after.CreateDrawingSession())
        {
            ds.Blend = CanvasBlend.Copy;
            ds.DrawImage(scene);
        }

        using var drawn = new AlphaMaskEffect { Source = after, AlphaMask = inMask };
        using var kept = new AlphaMaskEffect { Source = before, AlphaMask = outMask };
        using var both = new ArithmeticCompositeEffect { Source1 = drawn, Source2 = kept, MultiplyAmount = 0, Source1Amount = 1, Source2Amount = 1, Offset = 0 };
        using var result = scene.CreateDrawingSession();
        result.Blend = CanvasBlend.Copy;
        result.DrawImage(both);
    }

    private static CanvasRenderTarget Mask(ICanvasResourceCreatorWithDpi sender, Size size, float dpi, CanvasGeometry geometry)
    {
        var mask = new CanvasRenderTarget(sender, (float) size.Width, (float) size.Height, dpi);
        using var ds = mask.CreateDrawingSession();
        ds.Clear(Colors.Transparent);
        ds.FillGeometry(geometry, Colors.White);
        return mask;
    }

    #endregion
}
