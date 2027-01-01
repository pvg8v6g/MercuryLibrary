using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;

namespace DemoApp.Checks;

/// <summary>Water in a 3D scene next to the same water on a flat canvas.</summary>
internal static class WaterShots
{
    private const int Tiles = 21;
    private const float Step = 4, Level = 5 * 48;

    private static readonly float Sin = MathF.Sin(MathF.PI / 6), Cos = MathF.Cos(MathF.PI / 6);

    public static async Task<List<string>> RunAsync(string game, string assets, string to)
    {
        var report = new List<string>();
        var heights = Bowl();
        var dirt = SceneShots.Repeated((await TerrainImage.LoadAsync(Path.Combine(assets, "dirt.png")))!, 4);
        using var renderer = new SceneRenderer();

        // the water's corner at the top left of the picture, so a pixel of it is one of the flat water's
        var scene = new Scene { Camera = new SceneCamera(new Vector3(Tiles / 2f, -Tiles / 2f, 0), Tiles * Sin) };
        scene.Lands.Add(new SceneLand { Heights = heights, Ground = dirt });
        foreach (var scale in new[] { 1, 2 })
        {
            var (width, height, bed) = (FlatWater.Width * scale, FlatWater.Height * scale, $"bed_{scale}");
            scene.Waters.Clear();
            await SceneShots.SaveAsync(renderer, scene, width, height, Path.Combine(to, bed + ".png"));
            await File.WriteAllBytesAsync(Path.Combine(to, bed + ".heights"), MemoryMarshal.AsBytes(Seen(heights, width, height, scale).AsSpan()).ToArray());
            foreach (var name in FlatWater.Names)
            {
                var water = new SceneWater(FlatWater.Make(name));
                water.SetGround(heights);
                scene.Waters.Set([water]);
                using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), width, height, 96);
                for (var i = 0; i <= FlatWater.Frames; i++)
                {
                    FlatWater.Act(water.Water, name, i);
                    renderer.Draw(target.Device, target, scene, i / 30.0);
                }

                await target.SaveAsync(Path.Combine(to, $"{name}_{scale}_scene.png"));
            }
        }

        await FlatWater.RunAsync(to, to);

        // somebody wading, and the same place while it dries
        var body = new SceneModel(await SceneShots.LoadAsync(game, "tavren")) { IsSeenThrough = true, Motions = [new MotionLayer(MotionFile.Load(Path.Combine(game, "Motions", "tavren_walk.motion")), 0.2f)] };
        var boulder = new SceneModel(await SceneShots.LoadAsync(game, "boulder")) { Size = 0.8f };
        scene.Models.Set([body, boulder]);
        var pool = new SceneWater(FlatWater.Make("island_sea"));
        pool.SetGround(heights);
        scene.Waters.Set([pool]);
        Place(body, 6.6f, -9);
        Place(boulder, 8.4f, -8.5f);
        scene.Camera = new SceneCamera(body.At + new Vector3(0, 0, 0.7f), 6);
        using (var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1400, 800, 96))
        {
            for (var i = 0; i <= 300; i++)
            {
                pool.Water.Level = -0.16f * Math.Clamp((i - 60) / 60f, 0, 1);
                pool.SetContact(body, body.At.X, body.At.Y, 0.7f);
                renderer.Draw(target.Device, target, scene, i / 30.0);
                if (i is 59 or 125 or 200 or 300) await target.SaveAsync(Path.Combine(to, $"wade_{i}.png"));
            }
        }

        using (var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1920, 1080, 96))
        foreach (var hasWater in new[] { false, true, false, true })
        {
            pool.IsShown = hasWater;
            renderer.Draw(target.Device, target, scene, 11);
            _ = target.GetPixelBytes(0, 0, 1, 1);
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 200; i++)
            {
                renderer.Draw(target.Device, target, scene, 11 + (i / 60.0));
                _ = target.GetPixelBytes(0, 0, 1, 1);
            }

            report.Add($"{(hasWater ? "with" : "without")} water: {watch.Elapsed.TotalMilliseconds / 200:0.00} ms a frame at 1920 x 1080");
        }

        return report;

        void Place(SceneModel model, float x, float y) => model.At = new Vector3(x, y, heights.GroundAt(x * 48, -y * 48) / 48);
    }

    // a lake with a beach, a steep wall behind it, a bank in front and a spire in the middle, in levels
    private static TerrainHeights Bowl()
    {
        const int size = (int) (Tiles * 48 / Step) + 1;
        var values = new float[size * size];
        for (var row = 0; row < size; row++)
        for (var column = 0; column < size; column++)
        {
            var (x, y) = (column * Step / 48, row * Step / 48);
            var value = 0.12f - (0.11f * Math.Clamp(x - 3 + (0.6f * MathF.Sin(y * 0.9f)), 0, 9));
            value = MathF.Max(value, 0.35f * Math.Clamp((4.2f - y + (0.3f * MathF.Sin(x * 1.3f))) * 4, -3, 1));
            value = MathF.Max(value, 0.25f * Math.Clamp((y - 17.5f + (0.4f * MathF.Sin(x))) * 2, -4, 1));
            value = MathF.Max(value, 0.4f - (1.1f * MathF.Max(0, new Vector2(x - 14, y - 10).Length() - 0.5f)));
            values[(row * size) + column] = value;
        }

        return new TerrainHeights(size, size, values, Step, Step, Level);
    }

    // how high what's seen at every pixel is
    private static float[] Seen(TerrainHeights heights, int width, int height, int scale)
    {
        var seen = new float[width * height];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                // along the look, from the highest ground down. What's higher is further north on the same pixel
                var (across, flat) = ((x + 0.5f) / scale, (y + 0.5f) / scale);
                float Under(float level) => heights.GroundAt(across, Math.Clamp((flat + (level * Level * Cos)) / Sin, 0, heights.Depth)) / Level;
                var level = heights.Max + 0.01f;
                while (level > heights.Min && Under(level) < level) level -= 0.002f;
                var (under, over) = (level, level + 0.002f);
                for (var i = 0; i < 12; i++)
                {
                    var middle = (under + over) / 2;
                    if (Under(middle) < middle) over = middle;
                    else under = middle;
                }

                seen[(y * width) + x] = under;
            }
        });
        return seen;
    }
}
