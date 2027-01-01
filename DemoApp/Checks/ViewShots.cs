using System.Numerics;
using System.Reflection;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;
using Windows.UI;

namespace DemoApp.Checks;

/// <summary>
/// Draws what a TerrainView and an EffekseerEffect on a flat canvas show into files, to compare with those of another
/// version of the library. Both drawers are internal, so they're reached by name.
/// </summary>
internal static class ViewShots
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly Library = typeof(TerrainHeights).Assembly;

    public static async Task<List<string>> RunAsync(string assets, string effects, string to)
    {
        var report = new List<string>();
        var device = CanvasDevice.GetSharedDevice();
        var grass = SceneShots.Repeated((await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!, 4);
        var rock = (await TerrainImage.LoadAsync(Path.Combine(assets, "rock.png")))!;
        var other = (await TerrainImage.LoadAsync(Path.Combine(assets, "dirt.png")))!;

        // hills, a cliff and a hole, with everything a view can show on them
        const int size = 200;
        var values = new float[size * size];
        var (cover, share, overlay) = (new byte[size * size * 4], new byte[size * size * 4], new byte[size * size * 4]);
        for (var i = 0; i < values.Length; i++)
        {
            var (x, y) = (i % size, i / size);
            values[i] = (0.4f * MathF.Sin(x * 0.05f) * MathF.Cos(y * 0.04f)) + (2 * Math.Clamp((x - 100 + (6 * MathF.Sin(y * 0.1f))) * 0.3f, 0, 1));
            if (x is > 20 and < 40 && y is > 150 and < 170) values[i] = float.NaN;
            (cover[i * 4], cover[(i * 4) + 1], cover[(i * 4) + 2], cover[(i * 4) + 3]) = ((byte) (x is > 90 and < 110 ? 255 : 0), (byte) (y / 2), (byte) (y > 160 ? 255 : 0), 255);
            (share[i * 4], share[(i * 4) + 1]) = y < 100 ? ((byte) 255, (byte) 0) : ((byte) 0, (byte) 255);
            if (x / 10 % 2 == 0) (overlay[i * 4], overlay[(i * 4) + 3]) = (120, 120);
        }

        var tilted = TerrainHeights.FromTiltedMap(size, size, values, 5, 30, 70);
        var level = new TerrainHeights(size, size, values, 5, 5, 70);
        var both = new RockSurface([new RockTexture(rock, other), new RockTexture(other)], new TerrainImage(size, size, cover)) { Shares = [new TerrainImage(size, size, share)], WaterColor = Color.FromArgb(150, 22, 58, 66), Seed = 5 };
        var detail = new GroundDetail(other, 300, 300, 300, 200);
        var laid = new TerrainImage(size, size, overlay);

        var draw = Library.GetType("MercuryLibrary.TerrainComponents.TerrainRenderer")!;
        var frameType = Library.GetType("MercuryLibrary.TerrainComponents.TerrainFrame")!;
        var renderer = (IDisposable) Activator.CreateInstance(draw, true)!;
        foreach (var (name, heights, mode, isTilted, surface, sharp, over, brush, seesBehind) in new[]
                 {
                     ("plain", level, TerrainViewMode.Orbit, false, null, null, null, Vector3.Zero, false),
                     ("rock", tilted, TerrainViewMode.Orbit, true, both, null, null, Vector3.Zero, true),
                     ("all", tilted, TerrainViewMode.Orbit, true, both, detail, laid, new Vector3(500, 900, 80), true),
                     ("walk", tilted, TerrainViewMode.Walk, true, both, detail, null, Vector3.Zero, true),
                     ("game", tilted, TerrainViewMode.Game, true, both, detail, null, new Vector3(500, 900, 80), false)
                 })
        {
            var camera = new TerrainCamera();
            Call(camera, "SetHeights", heights, null);
            Call(camera, "SetMode", mode);
            var view = (Matrix4x4) Call(camera, "ViewProjection", 900f, 700f, 1f)!;
            var frame = frameType.GetConstructors(Any).First(x => x.GetParameters().Length > 1)
                .Invoke([900f, 700f, 96f, heights, grass, 0f, 0.8f, new Vector4(0.5f, 0.6f, 0.7f, 1), view, over, brush, isTilted, surface, sharp, seesBehind]);
            await ((CanvasRenderTarget) Call(renderer, "Draw", device, frame)!).SaveAsync(Path.Combine(to, $"view_{name}.png"));
        }

        renderer.Dispose();

        // three flat effects with their screen-wide parts, a mirrored and sized one among them
        var flat = Library.GetType("MercuryLibrary.Effekseer.EffekseerRenderer")!;
        foreach (var effect in Directory.GetFiles(effects, "*.efkefc").Order().Where((_, i) => i % 5 == 0))
        foreach (var isPlain in new[] { true, false })
        {
            var player = (IDisposable) Activator.CreateInstance(flat, true)!;
            var sprite = new EffekseerEffect { EffectPath = effect, X = 450, Y = 400, Mirror = !isPlain, Scale = isPlain ? 1 : 0.6f, RotateX = isPlain ? 0 : 40 };
            sprite.Play();
            using var target = new CanvasRenderTarget(device, 900, 700, 96);
            for (var i = 0; i <= 50; i++)
            {
                using (var session = target.CreateDrawingSession()) session.Clear(Color.FromArgb(255, 40, 70, 40));
                Call(player, "BeginFrame", device, i / 60.0);
                Call(player, "Draw", device, target, sprite);
                Call(player, "EndFrame", device);
                if (i is 20 or 50) await target.SaveAsync(Path.Combine(to, $"flat_{Path.GetFileNameWithoutExtension(effect)}_{isPlain}_{i}.png"));
            }

            report.Add($"{Path.GetFileName(effect)}: {sprite.Error ?? "no error"}, {sprite.Length} frames long");
            player.Dispose();
        }

        return report;
    }

    private static object? Call(object on, string name, params object?[] with) =>
        on.GetType().GetMethods(Any).Single(x => x.Name == name && x.GetParameters().Length == with.Length).Invoke(on, with);
}
