using System.Numerics;
using Microsoft.Graphics.Canvas;
using Windows.Foundation;
using Windows.UI;

namespace MercuryLibrary.ImageComponents;

public enum WeatherKind
{
    // streaks falling fast, angled by the wind, with small splashes on the ground
    Rain,

    // flakes drifting down and swaying
    Snow,

    // grey flakes tumbling slowly, with glowing embers rising among them
    Ash
}

/// <summary>
/// Rain, snow or ash falling over an area of the canvas (the whole canvas when Width and Height are 0). Put it in the
/// canvas' Sprites like any picture: it's drawn over everything before it in the list. It moves on its own with the
/// canvas' running time. Every particle's place is worked out from the time, so there is nothing to update and any
/// amount costs no memory. Set ScrollX and ScrollY to the camera's position so the weather stays put in the world
/// when the view moves, instead of sliding along with the screen.
/// </summary>
public class Weather : PictureBox
{
    #region Constants

    // never more particles than this, however big the area or the amount
    private const int MaxParticles = 6000;

    #endregion

    #region Properties

    public WeatherKind Kind
    {
        get;
        set => SetField(ref field, value);
    }

    // the area's size, 0 is the whole canvas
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

    // particles in every 100 x 100 pixels at full intensity
    public float Amount
    {
        get;
        set => SetField(ref field, value);
    } = 6.0f;

    // 0 to 1: how much of the amount is falling. Fading it in and out brings particles in and out a few at a time
    public float Intensity
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // how fast it falls, 1 is normal
    public float Speed
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // pixels a second it's blown sideways, negative blows it left
    public float Wind
    {
        get;
        set => SetField(ref field, value);
    }

    // how big the particles are, 1 is normal
    public float Size
    {
        get;
        set => SetField(ref field, value);
    } = 1.0f;

    // the particles' color, its alpha is how see-through they are at most
    public Color Color
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(170, 200, 215, 235);

    // 0 to 1: the sky darkening under the weather (a storm), in the overcast color
    public float Overcast
    {
        get;
        set => SetField(ref field, value);
    }

    public Color OvercastColor
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 30, 36, 52);

    // rain splashes on the ground
    public bool Splashes
    {
        get;
        set => SetField(ref field, value);
    } = true;

    // 0 to 1: how many of the ash particles are glowing embers rising instead
    public float Embers
    {
        get;
        set => SetField(ref field, value);
    } = 0.15f;

    public Color EmberColor
    {
        get;
        set => SetField(ref field, value);
    } = Color.FromArgb(255, 255, 140, 40);

    // where the view is in the world (the camera), so the weather stays put in the world as the view moves
    public float ScrollX
    {
        get;
        set => SetField(ref field, value);
    }

    public float ScrollY
    {
        get;
        set => SetField(ref field, value);
    }

    #endregion

    #region Drawing

    internal void Draw(CanvasDrawingSession session, Size canvas, double seconds)
    {
        var width = Width > 0 ? Width : (float) canvas.Width;
        var height = Height > 0 ? Height : (float) canvas.Height;
        var intensity = Math.Clamp(Intensity, 0.0f, 1.0f) * Math.Clamp(Opacity, 0.0f, 1.0f);
        if (width <= 0 || height <= 0 || intensity <= 0) return;

        var area = new Rect(X, Y, width, height);
        if (Overcast > 0) session.FillRectangle(area, WithAlpha(OvercastColor, OvercastColor.A / 255.0f * Math.Clamp(Overcast, 0.0f, 1.0f) * intensity));

        var count = (int) Math.Min(MaxParticles, Amount * width * height / 10_000.0f * Math.Clamp(Intensity, 0.0f, 1.0f));
        if (count <= 0) return;

        // the particles never leave the area: they're drawn inside it, wrapping around its edges
        using (session.CreateLayer(1.0f, area))
        {
            var fade = Math.Clamp(Opacity, 0.0f, 1.0f);
            switch (Kind)
            {
                case WeatherKind.Rain:
                    DrawRain(session, width, height, count, seconds, fade);
                    break;
                case WeatherKind.Snow:
                    DrawSnow(session, width, height, count, seconds, fade);
                    break;
                case WeatherKind.Ash:
                    DrawAsh(session, width, height, count, seconds, fade);
                    break;
            }
        }
    }

    private void DrawRain(CanvasDrawingSession session, float width, float height, int count, double seconds, float fade)
    {
        var size = Math.Max(Size, 0.1f);
        for (var i = 0; i < count; i++)
        {
            // closer drops are longer, faster and stronger
            var depth = 0.6f + (0.8f * Random(i, 1));
            var fall = 900.0f * Speed * depth;
            var length = 18.0f * size * depth;
            var (x, y) = Place(i, width, height, seconds, Wind * depth, fall);
            var slant = fall == 0 ? 0 : Wind * depth / fall;
            var direction = Vector2.Normalize(new Vector2(slant, 1.0f));

            var head = new Vector2(X + x, Y + y);
            var tail = head - (direction * length);
            var alpha = Color.A / 255.0f * (0.45f + (0.55f * Random(i, 2))) * fade;
            session.DrawLine(tail, head, WithAlpha(Color, alpha), Math.Max(1.0f, 1.2f * size * depth));
        }

        if (!Splashes) return;

        // a splash comes and goes at a new spot every cycle, about one for every four drops
        const float life = 0.25f;
        for (var i = 0; i < count / 4; i++)
        {
            var period = 0.5f + (0.6f * Random(i, 3));
            var time = seconds + (period * Random(i, 4));
            var cycle = Math.Floor(time / period);
            var age = (float) (time - (cycle * period));
            if (age > life) continue;

            var seed = (int) cycle;
            var x = Wrap((Random(i, 5 + seed) * width) - ScrollX, width);
            var y = Wrap((Random(i, 6 + seed) * height) - ScrollY, height);
            var grown = age / life;
            var radius = (1.0f + (4.0f * grown)) * size;
            var alpha = Color.A / 255.0f * (1.0f - grown) * fade;
            session.DrawEllipse(X + x, Y + y, radius * 1.6f, radius * 0.6f, WithAlpha(Color, alpha), Math.Max(1.0f, size));
        }
    }

    private void DrawSnow(CanvasDrawingSession session, float width, float height, int count, double seconds, float fade)
    {
        var size = Math.Max(Size, 0.1f);
        for (var i = 0; i < count; i++)
        {
            // bigger flakes are closer: they fall faster and drift more
            var depth = 0.5f + Random(i, 1);
            var fall = 60.0f * Speed * depth;
            var (x, y) = Place(i, width, height, seconds, Wind * depth, fall);

            var sway = (10.0f + (20.0f * Random(i, 2))) * depth;
            var frequency = 0.4f + Random(i, 3);
            x = Wrap(x + (float) (Math.Sin((seconds * frequency * Math.PI * 2.0) + (Random(i, 4) * 10.0)) * sway), width);

            var radius = (0.8f + (1.4f * depth)) * size;
            var alpha = Color.A / 255.0f * (0.55f + (0.45f * Random(i, 5))) * fade;
            session.FillCircle(X + x, Y + y, radius, WithAlpha(Color, alpha));
        }
    }

    private void DrawAsh(CanvasDrawingSession session, float width, float height, int count, double seconds, float fade)
    {
        var size = Math.Max(Size, 0.1f);
        var embers = Math.Clamp(Embers, 0.0f, 1.0f);
        for (var i = 0; i < count; i++)
        {
            var depth = 0.5f + Random(i, 1);
            var phase = Random(i, 4) * 10.0;

            // an ember rises, flickering, a flake of ash falls slowly and tumbles
            if (Random(i, 7) < embers)
            {
                var (ex, ey) = Place(i, width, height, seconds, Wind * depth, -35.0f * Speed * depth);
                ex = Wrap(ex + (float) (Math.Sin((seconds * 1.3) + phase) * 12.0 * depth), width);
                var flicker = 0.55f + (0.45f * (float) Math.Sin((seconds * 9.0) + phase));
                var glow = WithAlpha(EmberColor, 0.25f * flicker * fade);
                var core = WithAlpha(EmberColor, (0.6f + (0.4f * flicker)) * fade);
                session.FillCircle(X + ex, Y + ey, 3.0f * size * depth, glow);
                session.FillCircle(X + ex, Y + ey, 1.0f * size * depth, core);
                continue;
            }

            var (x, y) = Place(i, width, height, seconds, Wind * depth, 25.0f * Speed * depth);
            x = Wrap(x + (float) (Math.Sin((seconds * (0.3 + Random(i, 3))) + phase) * 30.0 * depth), width);

            // the flake turns as it falls: it looks thinner edge on
            var radius = (0.8f + depth) * size;
            var turn = Math.Abs((float) Math.Cos((seconds * (1.0 + (2.0 * Random(i, 2)))) + phase));
            var alpha = Color.A / 255.0f * (0.5f + (0.5f * Random(i, 5))) * fade;
            session.FillEllipse(X + x, Y + y, radius, Math.Max(0.4f, radius * turn), WithAlpha(Color, alpha));
        }
    }

    #endregion

    #region Private Methods

    // where particle i is: its own spot moved along by the fall and the wind, kept in the world by the scroll and
    // wrapped around the area
    private (float X, float Y) Place(int i, float width, float height, double seconds, float wind, float fall)
    {
        var x = (Random(i, 8) * width) + (float) (seconds * wind) - ScrollX;
        var y = (Random(i, 9) * height) + (float) (seconds * fall) - ScrollY;
        return (Wrap(x, width), Wrap(y, height));
    }

    private static float Wrap(float value, float size)
    {
        var wrapped = value % size;
        return wrapped < 0 ? wrapped + size : wrapped;
    }

    // the same number from 0 to 1 every time for the particle and the use
    private static float Random(int i, int use)
    {
        unchecked
        {
            var hash = (uint) ((i * 73856093) ^ (use * 19349663)) + 0x9E3779B9u;
            hash ^= hash >> 16;
            hash *= 0x7FEB352Du;
            hash ^= hash >> 15;
            hash *= 0x846CA68Bu;
            hash ^= hash >> 16;
            return (hash & 0xFFFFFF) / (float) 0x1000000;
        }
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        return Color.FromArgb((byte) Math.Clamp(alpha * 255.0f, 0, 255), color.R, color.G, color.B);
    }

    #endregion
}
