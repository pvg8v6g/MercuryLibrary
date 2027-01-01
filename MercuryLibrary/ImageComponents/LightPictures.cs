using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.Graphics.DirectX;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// What a light is drawn with: the art's heights and floor plan round it, and its shader. Lights take turns with one set,
/// since making and dropping these large pictures for every light of every frame is slow. Canvases that draw at the same
/// time each have a set of their own.
/// </summary>
internal sealed class LightPictures(CanvasDevice device, int width, int height, byte[] shader) : IDisposable
{
    #region Constants

    // they grow in steps, so a light a little larger than the last doesn't need new ones
    private const int Step = 256;

    #endregion

    #region Fields

    private static readonly Lock Gate = new();
    private static readonly List<LightPictures> Idle = [];

    #endregion

    #region Properties

    public CanvasRenderTarget Field { get; } = new(device, width, height, 96, DirectXPixelFormat.R32G32B32A32Float, CanvasAlphaMode.Premultiplied);

    public CanvasRenderTarget PlanField { get; } = new(device, width, height, 96, DirectXPixelFormat.R32G32B32A32Float, CanvasAlphaMode.Premultiplied);

    public PixelShaderEffect Effect { get; } = new(shader);

    #endregion

    #region Methods

    /// <summary>A set at least this large that nobody else draws with. Give it back when the light is drawn.</summary>
    public static LightPictures Take(CanvasDevice device, int width, int height, byte[] shader)
    {
        LightPictures? found = null;
        lock (Gate)
        {
            // what was made on a device that was lost is of no use any more
            foreach (var old in Idle.Where(x => !x.IsOn(device)).ToArray()) Leave(old);
            if (Idle.Count > 0)
            {
                found = Idle[^1];
                Idle.RemoveAt(Idle.Count - 1);
            }
        }

        var (wide, high) = found?.Size ?? (0, 0);
        if (found is not null && wide >= width && high >= height) return found;

        found?.Dispose();
        return new LightPictures(device, Math.Max(wide, Stepped(width)), Math.Max(high, Stepped(height)), shader);
    }

    public void GiveBack()
    {
        lock (Gate) Idle.Add(this);
    }

    /// <summary>Gives the memory of the sets nobody draws with back. They're made again when they're needed.</summary>
    public static void LetGo()
    {
        lock (Gate)
        {
            foreach (var set in Idle.ToArray()) Leave(set);
        }
    }

    public void Dispose()
    {
        Effect.Dispose();
        PlanField.Dispose();
        Field.Dispose();
    }

    #endregion

    #region Private Methods

    private (int Width, int Height) Size => (width, height);

    private bool IsOn(CanvasDevice other) => ReferenceEquals(device, other);

    private static int Stepped(int size) => (size + Step - 1) / Step * Step;

    private static void Leave(LightPictures set)
    {
        Idle.Remove(set);
        set.Dispose();
    }

    #endregion
}
