using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// The drops a <see cref="Water"/>'s bigger splashes throw up, drawn over the scene. Get it from Water.Spray and put it
/// in the canvas' Sprites over the characters, so drops show in the air and where they land on the bank. It follows the
/// water's place on the canvas, so it needs no position of its own.
/// </summary>
public class WaterSpray : PictureBox
{
    #region Fields

    private readonly Water _water;

    #endregion

    #region Constructors

    internal WaterSpray(Water water)
    {
        _water = water;
    }

    #endregion

    #region Drawing

    internal void Draw(CanvasRenderTarget scene, double seconds)
    {
        var drops = _water.Drops(seconds);
        if (drops.Count == 0) return;

        using var ds = scene.CreateDrawingSession();
        foreach (var (position, radius, alpha, _) in drops)
        {
            ds.FillCircle(position, radius, Color.FromArgb((byte) (210 * alpha), 228, 240, 244));
        }
    }

    #endregion
}
