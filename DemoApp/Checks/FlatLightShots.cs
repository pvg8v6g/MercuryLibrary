using System.Diagnostics;
using System.Numerics;
using MercuryLibrary.CanvasComponents;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.SceneComponents;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;

namespace DemoApp.Checks;

/// <summary>
/// Lights of the flat canvas: pictures of them, and how they get on with other canvases that draw on the same graphics
/// device at the same time, as in an editor with a flat view and a 3D one.
/// </summary>
internal static class FlatLightShots
{
    private const int Size = 1008;

    public static async Task<List<string>> RunAsync(string game, string to, int seconds)
    {
        var report = new List<string>();
        var random = new Random(7);
        var heights = new float[Size * Size];
        for (var i = 0; i < heights.Length; i++)
        {
            var (x, y) = (i % Size, i / Size);
            heights[i] = (x / 120 % 3, y / 90 % 3) is (1, 1) ? (90 - (y % 90)) / 30f : x < 60 ? float.NaN : 0;
        }

        var art = new SceneHeights(Size, Size, heights);
        PointLight[] lights =
        [
            .. Enumerable.Range(0, 91).Select(i => new PointLight
            {
                Radius = 60 + (i % 7 * 40), GroundX = random.Next(Size), GroundY = random.Next(Size), Elevation = 1 + (i % 3), Flicker = 0.4f, Seed = i, Heights = i % 5 == 0 ? null : art, RowsPerUnit = 30,
                ConeWidth = i % 6 == 0 ? 70 : 360, ConeDirection = i * 11, ScaleX = 1.3f, ScaleY = 1.3f, X = -100, Y = -60
            })
        ];
        foreach (var (name, chosen) in new[] { ("all", lights), ("one", lights[1..2]), ("two", lights[6..8]), ("flat", lights[5..6]) })
        {
            using var picture = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1400, 1000, 96);
            DrawLights(picture, chosen, 1.5);
            await picture.SaveAsync(Path.Combine(to, $"{name}.png"));
        }

        var model = await SceneShots.LoadAsync(game, "tavren");
        var (watch, flat, deep, isOver) = (Stopwatch.StartNew(), 0, 0, false);
        List<string> errors = [];
        Thread[] threads = [Started(Lights), Started(Scenes), Started(Scenes), Started(Tidying)];
        while (watch.Elapsed.TotalSeconds < seconds)
        {
            await Task.Delay(1000);
            await File.WriteAllTextAsync(Path.Combine(to, "so far.txt"), $"{watch.Elapsed.TotalSeconds:0} s: {flat} flat pictures, {deep} scenes");
        }

        isOver = true;
        foreach (var thread in threads) thread.Join();
        report.Add($"{flat} flat pictures with {lights.Length} lights and {deep} scenes at the same time in {seconds} s, {errors.Count} errors");
        report.AddRange(errors.Take(5));
        return report;

        Thread Started(Action<CanvasDevice> work)
        {
            var thread = new Thread(() =>
            {
                while (!isOver)
                {
                    try
                    {
                        work(CanvasDevice.GetSharedDevice());
                    }
                    catch (Exception e)
                    {
                        lock (errors) errors.Add($"{watch.Elapsed.TotalSeconds:0.0} s: {e}");
                    }
                }
            });
            thread.Start();
            return thread;
        }

        void Lights(CanvasDevice device)
        {
            using var picture = new CanvasRenderTarget(device, 1400, 1000, 96);
            DrawLights(picture, lights, watch.Elapsed.TotalSeconds);
            Interlocked.Increment(ref flat);
        }

        // a view that comes, draws for a moment and goes
        void Scenes(CanvasDevice device)
        {
            var scene = new Scene { Camera = new SceneCamera(new Vector3(0, 0, 1), 6) };
            for (var i = 0; i < 8; i++) scene.Models.Add(new SceneModel(model) { At = new Vector3(i - 4, 0, 0) });
            for (var i = 0; i < 4; i++) scene.Lights.Add(new SceneLight(new PointLight { Radius = 220, Seed = i }) { At = new Vector3((i * 2) - 4, -1, 1.5f) });
            scene.Darkness = new LightMap { Ambient = Colors.DarkSlateBlue };
            using var renderer = new SceneRenderer();
            using var picture = new CanvasRenderTarget(device, 1280, 720, 96);
            for (var i = 0; i < 40 && !isOver; i++)
            {
                renderer.Draw(device, picture, scene, watch.Elapsed.TotalSeconds);
                Interlocked.Increment(ref deep);
                Thread.Sleep(8);
            }
        }

        void Tidying(CanvasDevice device)
        {
            Thread.Sleep(700);
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            GC.WaitForPendingFinalizers();
        }
    }

    private static void DrawLights(CanvasRenderTarget picture, IReadOnlyList<PointLight> lights, double seconds)
    {
        using (var session = picture.CreateDrawingSession()) session.Clear(Colors.Black);
        foreach (var light in lights) SceneDrawing.Draw(light, picture, picture, seconds);
    }
}
