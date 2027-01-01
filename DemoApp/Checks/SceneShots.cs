using System.Diagnostics;
using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;

namespace DemoApp.Checks;

/// <summary>Draws 3D scenes into files without a window.</summary>
internal static class SceneShots
{
    // the 3D test program's pixels to one of its units, at a zoom of 1
    private const float TestPixels = 92 / (1.7f * 1.12f);

    public static async Task<List<string>> RunAsync(string game, string assets, string effect, string to)
    {
        var report = new List<string>();
        var tavren = await LoadAsync(game, "tavren");
        var stand = MotionFile.Load(Path.Combine(game, "Motions", "tavren_stand.motion"));
        var grass = (await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!;
        var rock = (await TerrainImage.LoadAsync(Path.Combine(assets, "rock.png")))!;
        var body = new SceneModel(tavren) { Motions = [new MotionLayer(stand, 0)], IsSeenThrough = true };

        // as Tale3DTest --near draws him
        const float grassSize = 252 / TestPixels;
        var scene = new Scene { Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 1300 / (TestPixels * 14)) };
        scene.Lands.Add(new SceneLand { Heights = new TerrainHeights(2, 2, [0, 0, 0, 0], 480, 480), Ground = Repeated(grass, 4), At = new Vector3(-2 * grassSize, 2 * grassSize, 0), PixelsPerTile = 480 / (4 * grassSize) });
        scene.Models.Add(body);
        using (var renderer = new SceneRenderer())
        {
            for (var i = 0; i < 4; i++)
            {
                body.Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, i * MathF.PI / 2);
                await SaveAsync(renderer, scene, 1000, 1300, Path.Combine(to, $"tavren_{i}.png"));
            }
        }

        // the proof: an effect behind him and behind a cliff, in front of both, and on the ground
        var proof = new Scene { Camera = new SceneCamera(new Vector3(0.6f, 0, 0.8f), 5.5f), Sky = new Vector4(0.3f, 0.4f, 0.5f, 1) };
        proof.Lands.Add(Cliff(grass, rock));
        body.Turn = Quaternion.Identity;
        body.Motions = [new MotionLayer(MotionFile.Load(Path.Combine(game, "Motions", "tavren_cast.motion")), 0.5f)];
        proof.Models.Add(body);
        foreach (var (name, place) in new (string, Action<SceneEffect>)[]
                 {
                     ("behind", x => (x.At, x.Stance) = (new Vector3(0.7f, 0.9f, 0.6f), SceneEffectStance.FacesCamera)),
                     ("in_front", x => (x.At, x.Stance) = (new Vector3(0.7f, -1.8f, 0.6f), SceneEffectStance.FacesCamera)),
                     ("standing", x => x.At = new Vector3(0, 0, 0.05f)),
                     ("lying", x => (x.At, x.Stance) = (new Vector3(0, 0, 0.03f), SceneEffectStance.Lies)),
                     ("on_top", x => (x.At, x.IsOnTop) = (new Vector3(0.7f, 0.9f, 0.6f), true))
                 })
        {
            var playing = new EffekseerEffect { EffectPath = effect, Scale = 0.4f };
            playing.Play();
            var shown = new SceneEffect(playing);
            place(shown);
            proof.Effects.Set([shown]);
            using var renderer = new SceneRenderer();
            using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1100, 900, 96);
            for (var i = 0; i <= 90; i++)
            {
                renderer.Draw(target.Device, target, proof, i / 60.0);
                if (i is 15 or 30 or 45 or 60) await target.SaveAsync(Path.Combine(to, $"proof_{name}_{i}.png"));
            }

            report.Add($"{name}: {playing.Error ?? "no error"}, {playing.Length} frames long");
        }

        // how long a frame takes, waiting for the card to finish at the end
        proof.Effects.Clear();
        using (var renderer = new SceneRenderer())
        using (var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1920, 1080, 96))
        {
            renderer.Draw(target.Device, target, proof, 0);
            _ = target.GetPixelBytes(0, 0, 1, 1);
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 300; i++) renderer.Draw(target.Device, target, proof, i / 60.0);
            _ = target.GetPixelBytes(0, 0, 1, 1);
            report.Add($"{watch.Elapsed.TotalMilliseconds / 300:0.00} ms a frame at 1920 x 1080");
        }

        return report;
    }

    /// <summary>A walk and a run from four sides, as Tale3DTest --walk draws them.</summary>
    public static async Task WalksAsync(string game, string assets, string to)
    {
        var grass = (await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!;
        using var renderer = new SceneRenderer();
        var scene = new Scene { Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 520 / (TestPixels * 5.5f)) };
        scene.Lands.Add(Level(grass));
        foreach (var name in new[] { "tavren", "elise", "garrick", "sabine" })
        {
            var folder = Directory.CreateDirectory(Path.Combine(to, name)).FullName;
            MotionFile Motion(string what) => MotionFile.Load(Path.Combine(game, "Motions", $"{name}_{what}.motion"));
            var (walk, run) = (Motion("walk"), Motion("run"));
            var body = new SceneModel(await LoadAsync(game, name)) { IsSeenThrough = true };
            scene.Models.Set([body]);
            foreach (var (side, turn) in new[] { ("front", 0f), ("left", -MathF.PI / 2), ("back", MathF.PI), ("turned", 0.7f) })
            foreach (var (gait, motion) in new[] { ("walk", walk), ("run", run) })
            for (var i = 0; i < 8; i += 2)
            {
                body.Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn);
                body.Motions = [new MotionLayer(motion, i / 8f)];
                await SaveAsync(renderer, scene, 420, 520, Path.Combine(folder, $"{gait}_{side}_{i}.png"));
            }
        }
    }

    /// <summary>Tavren behind a tree and beside one, as Tale3DTest --props draws them but on level grass.</summary>
    public static async Task PropsAsync(string game, string assets, string to)
    {
        var (oak, boulder) = (await LoadAsync(game, "oak"), await LoadAsync(game, "boulder"));
        var grass = (await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!;
        var scene = new Scene();
        scene.Lands.Add(Level(grass));
        foreach (var (kind, x, y, turn, size) in new[]
                 {
                     (oak, -1.4f, -8.9f, 20f, 1.05f), (oak, 2.9f, -8, 145, 0.92f), (oak, -9.2f, -8.6f, 260, 1.12f), (oak, 9.6f, -2.9f, 75, 0.95f), (oak, 5, -10.6f, 310, 1.1f), (boulder, -4.9f, -3.2f, 35, 0.85f),
                     (boulder, 0.5f, -2.4f, 110, 1.1f), (boulder, 1.95f, -1.5f, 200, 0.6f), (boulder, 8.3f, -1.6f, 300, 0.7f), (boulder, 3.8f, -6.1f, 80, 0.75f), (oak, -8, -17.5f, 210, 1.1f), (oak, 0.4f, -18.2f, 65, 1.2f)
                 })
            scene.Models.Add(new SceneModel(kind) { At = new Vector3(x, y, 0), Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn * MathF.PI / 180), Size = size });
        var body = new SceneModel(await LoadAsync(game, "tavren")) { IsSeenThrough = true, Motions = [new MotionLayer(MotionFile.Load(Path.Combine(game, "Motions", "tavren_walk.motion")), 0.1f)] };
        scene.Models.Add(body);
        using var renderer = new SceneRenderer();
        foreach (var (name, x, y, turn, zoom) in new[] { ("6_behind_tree", -1.9f, -7.2f, 0.4f, 3f), ("8_tree_near", -0.2f, -9.4f, -0.6f, 6) })
        {
            (body.At, body.Turn) = (new Vector3(x, y, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn));
            scene.Camera = new SceneCamera(body.At + new Vector3(0, 0, 0.7f), 900 / (TestPixels * zoom));
            await SaveAsync(renderer, scene, 1500, 900, Path.Combine(to, name + ".png"));
        }
    }

    // grass with its texture where the test program has it
    private static SceneLand Level(TerrainImage grass)
    {
        const float grassSize = 252 / TestPixels;
        return new SceneLand { Heights = new TerrainHeights(2, 2, [0, 0, 0, 0], 480, 480), Ground = Repeated(grass, 8), At = new Vector3(-4 * grassSize, 4 * grassSize, 0), PixelsPerTile = 480 / (8 * grassSize) };
    }

    public static Task<LoadedModel> LoadAsync(string game, string name) => LoadedModel.LoadAsync(Path.Combine(game, "Models", name, name + ModelFile.Extension));

    public static async Task SaveAsync(SceneRenderer renderer, Scene scene, int width, int height, string path, double seconds = 0)
    {
        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), width, height, 96);
        renderer.Draw(target.Device, target, scene, seconds);
        await target.SaveAsync(path);
    }

    // level grass with a cliff to the right, in front of where he stands
    private static SceneLand Cliff(TerrainImage grass, TerrainImage rock)
    {
        const int size = 241;
        const float step = 4;
        var heights = new float[size * size];
        for (var row = 0; row < size; row++)
        for (var column = 0; column < size; column++)
        {
            // in tiles from his spot, north up
            var (x, y) = ((column * step / 48) - 10, 10 - (row * step / 48));
            var inside = MathF.Min(x - 1.1f - (0.12f * MathF.Sin(y * 5)), MathF.Min(y + 1.5f + (0.1f * MathF.Sin(x * 4)), 0.4f - y));
            heights[(row * size) + column] = 1.5f * Math.Clamp(0.5f + (inside * 4), 0, 1);
        }

        var cover = new TerrainImage(1, 1, [0, 0, 0, 255]);
        return new SceneLand
        {
            Heights = new TerrainHeights(size, size, heights, step, step, 48), Ground = Repeated(grass, 4), At = new Vector3(-10, 10, 0),
            Rock = new RockSurface([new RockTexture(rock)], cover) { PixelsPerMetre = 48, MetresPerUnit = 1, TextureSize = 3 }
        };
    }

    public static TerrainImage Repeated(TerrainImage picture, int times)
    {
        var (width, height) = (picture.Width * times, picture.Height * times);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < times; x++) picture.Pixels.AsSpan(y % picture.Height * picture.Width * 4, picture.Width * 4).CopyTo(pixels.AsSpan(((y * width) + (x * picture.Width)) * 4));
        return new TerrainImage(width, height, pixels);
    }
}
