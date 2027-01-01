using System.Diagnostics;
using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;
using Windows.Foundation;
using Windows.UI;

namespace DemoApp.Checks;

/// <summary>A world as big as a game's, with everything in it at once: how long a frame takes on a run across it, and what it needs of the memory.</summary>
internal static class WorldShots
{
    private const int MapTiles = 21;

    public static async Task<List<string>> RunAsync(string game, string assets, string lands, string to)
    {
        var report = new List<string>();
        Note("before anything");
        var grass = (await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!;
        var dirt = (await TerrainImage.LoadAsync(Path.Combine(assets, "dirt.png")))!;
        RockTexture[] kinds = [new((await TerrainImage.LoadAsync(Path.Combine(assets, "rock.png")))!)];
        TerrainImage[] grounds = [grass, dirt];
        SceneLand[] all = [.. Directory.GetFiles(lands, "*.land").Order(StringComparer.Ordinal).AsParallel().AsOrdered().Select(x => LandShots.Read(x, new TerrainImage(1, 1, [0, 0, 0, 255]), kinds))];
        foreach (var land in all) (land.Ground, land.Surface) = (null, new GroundSurface(grounds, [Paths(land.At)]));
        var scene = new Scene();
        scene.Lands.Set(all);
        Note($"{all.Length} maps read");

        // trees and rocks everywhere, people who stand and walk, lamps among them
        Dictionary<string, LoadedModel> models = [];
        foreach (var name in new[] { "oak", "boulder", "barrels", "well", "woodpile", "farmhouse", "tavren", "elise", "garrick", "osric" }) models[name] = await SceneShots.LoadAsync(game, name);
        Note($"{models.Count} models read");
        MotionFile[] walks = [.. new[] { "tavren", "elise", "garrick" }.Select(x => MotionFile.Load(Path.Combine(game, "Motions", x + "_walk.motion")))];
        var random = new Random(4);
        List<SceneModel> people = [], things = [];
        List<SceneLight> lamps = [];
        foreach (var land in all)
        {
            for (var i = 0; i < 40; i++) things.Add(Put(models[i switch { < 24 => "oak", < 34 => "boulder", < 36 => "barrels", < 38 => "well", _ => "woodpile" }], land));
            things.Add(Put(models["farmhouse"], land));
            for (var i = 0; i < 8; i++)
            {
                var one = Put(models[(i % 4) switch { 0 => "tavren", 1 => "elise", 2 => "garrick", _ => "osric" }], land);
                one.Motions = [new MotionLayer(walks[i % 3], 0)];
                people.Add(one);
            }

            for (var i = 0; i < 6; i++)
            {
                var spot = Put(models["well"], land).At;
                lamps.Add(new SceneLight(new PointLight { Radius = 220, Flicker = 0.4f, Seed = i }) { At = spot + new Vector3(0, 0, 1.5f) });
            }
        }

        var body = new SceneModel(models["tavren"]) { IsSeenThrough = true, Motions = [new MotionLayer(walks[0], 0)] };
        scene.Models.Set([.. things, .. people, body]);
        foreach (var land in all.Where((_, i) => i % 3 == 0))
        {
            var water = new SceneWater(new Water()) { At = land.At };
            water.SetRegions([new WaterRegion(new Rect(0, 500, 1008, 260), -0.3f, 0.1f, new Vector2(20, 0))], 1008, 1008);
            water.Water.Level = 0.02f;
            water.SetGround(land.Heights!);
            scene.Waters.Add(water);
        }

        Note($"{things.Count} props, {people.Count} people, {lamps.Count} lamps and {scene.Waters.Count} waters placed");
        var (right, bottom) = (all.Max(x => x.At.X) + MapTiles, -all.Min(x => x.At.Y) + MapTiles);
        foreach (var (name, isNight, hasShadows, hasPeople, hasSun) in new[] { ("day", false, true, true, true), ("day without the sun's shadow", false, true, true, false), ("night", true, true, true, true), ("night without lamps' shadows", true, false, true, true), ("night without people", true, true, false, true) })
        {
            foreach (var one in people) one.IsShown = hasPeople;
            foreach (var one in lamps) one.Light.CastsShadows = hasShadows;
            scene.Sun = SceneSun.Usual with { HasShadows = hasSun };
            scene.Darkness = isNight ? new LightMap { Ambient = Color.FromArgb(255, 62, 74, 128) } : null;
            scene.Fog = isNight ? new Fog { Density = 0.3f } : null;
            scene.Lights.Set(isNight ? lamps : []);
            using var renderer = new SceneRenderer();
            using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1920, 1080, 96);
            List<double> times = [], own = [];
            var allocated = GC.GetTotalAllocatedBytes();
            var watch = new Stopwatch();
            const int frames = 1300;
            for (var i = 0; i < frames; i++)
            {
                // from one corner to the other at the speed of a run
                var way = Math.Min(i * 7.5f / 60 * 1.2f, right - 24);
                var at = new Vector3(12 + way, -Math.Min(bottom - 6, 6 + (way * (bottom - 12) / (right - 24))), 0);
                body.At = at with { Z = LandShots.HeightAt(all, at.X, at.Y) };
                foreach (var one in people.Append(body)) one.Motions = [one.Motions[0] with { Through = i / 60f % 1 }];
                scene.Camera = new SceneCamera(body.At + new Vector3(0, 0, 0.7f), 11.8f);
                watch.Restart();
                renderer.Draw(target.Device, target, scene, i / 60.0);
                own.Add(watch.Elapsed.TotalMilliseconds);
                _ = target.GetPixelBytes(0, 0, 1, 1);
                times.Add(watch.Elapsed.TotalMilliseconds);
                if (i is 200 or 700 or 1200) await target.SaveAsync(Path.Combine(to, $"{name}_{i}.png"));
            }

            var slow = Enumerable.Range(1, frames - 1).Where(i => times[i] > 16).ToArray();
            report.Add($"   slow ones, processor and then graphics card: {string.Join(", ", slow.Take(40).Select(i => $"{i}: {own[i]:0}+{times[i] - own[i]:0}"))}");
            report.Add($"{name}: first frame {times[0]:0} ms. Then middle {Middle(times):0.0} ms, of them {Middle(own):0.0} on the processor, 99 of 100 under {times.Skip(1).Order().ElementAt((frames - 1) * 99 / 100):0.0}, over 16 ms: {times.Skip(1).Count(x => x > 16)} of {frames}, longest {times.Skip(1).Max():0}. {(GC.GetTotalAllocatedBytes() - allocated) / 1024 / frames} KB of memory a frame");
            Note($"after the {name}");
        }

        return report;

        static double Middle(List<double> times) => times.Order().ElementAt(times.Count / 2);

        SceneModel Put(LoadedModel model, SceneLand land)
        {
            var (x, y) = (land.At.X + 0.5f + (random.NextSingle() * 20), land.At.Y - 0.5f - (random.NextSingle() * 20));
            return new SceneModel(model) { At = new Vector3(x, y, LandShots.HeightAt([land], x, y)), Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, random.NextSingle() * MathF.Tau) };
        }

        void Note(string when)
        {
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            var info = GC.GetGCMemoryInfo();
            using var me = Process.GetCurrentProcess();
            report.Add($"memory {when}: {me.WorkingSet64 >> 20} MB in all, {me.PrivateMemorySize64 >> 20} MB its own, {GC.GetTotalMemory(true) >> 20} MB of it the app's objects. Free on the computer: {(info.TotalAvailableMemoryBytes - info.MemoryLoadBytes) >> 20} MB");
        }
    }

    // a path winding through the grass, the same one over every border
    private static TerrainImage Paths(Vector3 corner)
    {
        const int size = 252;
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++)
        {
            var (x, y) = (corner.X + ((i % size + 0.5f) * MapTiles / size), corner.Y - ((i / size + 0.5f) * MapTiles / size));
            var path = (byte) (255 * Math.Clamp(1.2f - MathF.Abs(MathF.Sin(x * 0.15f) + (y * 0.1f) - MathF.Round(y * 0.1f / 2) * 2) * 4, 0, 1));
            (pixels[i * 4], pixels[(i * 4) + 1]) = ((byte) (255 - path), path);
        }

        return new TerrainImage(size, size, pixels);
    }
}
