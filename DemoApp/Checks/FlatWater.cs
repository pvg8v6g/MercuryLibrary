using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.CanvasComponents;
using MercuryLibrary.ImageComponents;
using Microsoft.Graphics.Canvas;
using Windows.Foundation;

namespace DemoApp.Checks;

/// <summary>Water on a flat canvas over pictures of its bed and their heights, as the 2D game draws it. Every kind once, to compare with another drawing of it.</summary>
internal static class FlatWater
{
    public const int Width = 1008, Height = 504;

    public static readonly string[] Names = ["sea", "island_sea", "river", "swamp", "waves", "dam"];

    // the last frame, the one that's compared
    public const int Frames = 75;

    public static Water Make(string name)
    {
        WaterRegion[] regions = name switch
        {
            "river" =>
            [
                new WaterRegion(new Rect(0, 0, 460, Height), -1, 0, new Vector2(0, 90), 32, "river", 0.8f), new WaterRegion(new Rect(460, 0, Width - 460, Height), -1, 0, new Vector2(30, 0), 32, "lake")
            ],
            "dam" => [new WaterRegion(new Rect(100, 40, 700, 400), -1, 0, Vector2.Zero, 32, null, 0, [new Vector2(100, 60), new Vector2(700, 40), new Vector2(800, 440), new Vector2(180, 400)])],
            _ => [new WaterRegion(new Rect(0, 0, Width, Height), -1, 0, Vector2.Zero)]
        };
        var water = new Water
        {
            Width = Width, Height = Height, Level = 0, RealSplashes = name == "waves", Regions = regions,
            Style = name switch
            {
                "river" => WaterStyle.ClearRiver, "swamp" => WaterStyle.Swamp, "dam" => WaterStyle.Dam with { Bed = new WaterBed { Hue = 190, HueStrength = 0.5f, Contrast = 1.2f, Brightness = 0.9f } },
                "waves" => WaterStyle.ClearRiver with { DeepDepth = 1.4f },
                "island_sea" => WaterStyle.Sea with
                {
                    Tint = new Vector3(0.4219f, 0.3674f, 0.3067f), ShoreBrightness = 1, BandContrast = 0, BandTint = Vector3.One, DeepColor = Vector3.Zero, DeepStart = 0.34f, DeepEnd = 0.52f, EdgeSoftness = 0.1f,
                    SurfaceColor = new Vector3(0.0674f, 0.1857f, 0.2128f)
                },
                _ => WaterStyle.Sea
            }
        };
        water.DryOut();
        return water;
    }

    /// <summary>What happens on it in a frame: somebody wades through, and things fall in.</summary>
    public static void Act(Water water, string name, int frame)
    {
        if (name is "swamp" or "river") water.SetContact("one", 400 + (frame * 0.6f), 270, 40);
        if (name is "swamp" or "sea") water.SetContact("two", 620, 300, 46);
        if (frame == 40 && name is "swamp" or "waves") water.Splash(500, 260, 2);
        if (frame == 55) water.Splash(300, 300, 0.3f);
    }

    /// <summary>Draws one onto the picture of its bed.</summary>
    public static async Task<CanvasRenderTarget> DrawAsync(string folder, string bed, string name)
    {
        var device = CanvasDevice.GetSharedDevice();
        using var picture = await CanvasBitmap.LoadAsync(device, Path.Combine(folder, bed + ".png"));
        var heights = new float[picture.SizeInPixels.Width * picture.SizeInPixels.Height];
        MemoryMarshal.Cast<byte, float>(await File.ReadAllBytesAsync(Path.Combine(folder, bed + ".heights"))).CopyTo(heights);
        var water = Make(name);
        water.ScaleX = water.ScaleY = (float) picture.SizeInPixels.Width / Width;
        water.Heights = new SceneHeights((int) picture.SizeInPixels.Width, (int) picture.SizeInPixels.Height, heights);
        water.RowsPerUnit = 5 * 48 * MathF.Cos(MathF.PI / 6) * water.ScaleX;
        var target = new CanvasRenderTarget(device, picture.SizeInPixels.Width, picture.SizeInPixels.Height, 96);
        for (var i = 0; i <= Frames; i++)
        {
            using (var session = target.CreateDrawingSession()) session.DrawImage(picture);
            Act(water, name, i);
            SceneDrawing.Draw(water, target, target, i / 30.0);
        }

        return target;
    }

    public static async Task RunAsync(string folder, string to)
    {
        foreach (var bed in new[] { "bed_1", "bed_2" })
        foreach (var name in Names)
        {
            using var drawn = await DrawAsync(folder, bed, name);
            await drawn.SaveAsync(Path.Combine(to, $"{name}_{bed[^1]}_flat.png"));
        }
    }
}
