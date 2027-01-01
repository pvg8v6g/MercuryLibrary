using System.Diagnostics;
using System.Numerics;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;

namespace DemoApp.Checks;

/// <summary>Joined maps of land in a 3D scene, each its own piece, from files of heights and rock: pictures, and how long they take.</summary>
internal static class LandShots
{
    // a map's pixels, tiles and those between two heights
    private const int MapTiles = 21;
    private const float Step = 2;

    // a level in map pixels, as tall as it really is
    private const float Level = 5 * 48.3193f;

    public static async Task<List<string>> RunAsync(string game, string assets, string lands, string to)
    {
        var report = new List<string>();
        var grass = SceneShots.Repeated((await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!, 4);
        RockTexture[] kinds = [new((await TerrainImage.LoadAsync(Path.Combine(assets, "rock.png")))!)];
        var files = Directory.GetFiles(lands, "*.land");
        var watch = Stopwatch.StartNew();
        var scene = new Scene();
        SceneLand[] all = [.. files.AsParallel().Select(x => Read(x, grass, kinds))];
        scene.Lands.Set(all);
        report.Add($"{files.Length} maps read in {watch.ElapsedMilliseconds} ms");

        var body = new SceneModel(await SceneShots.LoadAsync(game, "tavren")) { IsSeenThrough = true, Motions = [new MotionLayer(MotionFile.Load(Path.Combine(game, "Motions", "tavren_walk.motion")), 0.2f)] };
        scene.Models.Add(body);
        using var renderer = new SceneRenderer();
        foreach (var (name, x, y, turn, tall) in new[] { ("foot", 14f, -24f, 0f, 11.8f), ("ramp", 20, -18, 0.5f, 11.8f), ("top", 14f, -10, 0, 11.8f), ("behind", 20, -4.5f, 0, 11.8f), ("peaks", 34, -19, 0, 11.8f), ("near", 21, -17, 0.5f, 4), ("all", 21, -21, 0, 50) })
        {
            (body.At, body.Turn) = (new Vector3(x, y, HeightAt(all, x, y)), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn));
            scene.Camera = new SceneCamera(body.At + new Vector3(0, 0, 0.7f), tall);
            await SceneShots.SaveAsync(renderer, scene, 1600, 900, Path.Combine(to, name + ".png"));
        }

        // a run across all of it at 7.5 tiles a second, each frame waited for, so a land coming into view shows as a slow one
        var (right, bottom) = (all.Max(x => x.At.X) + MapTiles, -all.Min(x => x.At.Y) + MapTiles);
        using var fresh = new SceneRenderer();
        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1920, 1080, 96);
        var times = new List<double>();
        var slow = new List<string>();
        var paused = GC.GetTotalPauseDuration();
        var frames = (int) Math.Min(3000, (right - 24) / 7.5 * 60);
        for (var i = 0; i < frames; i++)
        {
            var at = new Vector3(12 + ((right - 24) * i / frames), -Math.Min(bottom - 6, 6 + ((bottom - 12) * i / frames)), 0);
            body.At = at with { Z = HeightAt(all, at.X, at.Y) };
            scene.Camera = new SceneCamera(body.At + new Vector3(0, 0, 0.7f), 11.8f);
            watch.Restart();
            fresh.Draw(target.Device, target, scene, i / 60.0);
            _ = target.GetPixelBytes(0, 0, 1, 1);
            times.Add(watch.Elapsed.TotalMilliseconds);
            if (i > 0 && times[^1] > 10) slow.Add($"{i}: {times[^1]:0.0} ms, of them {(GC.GetTotalPauseDuration() - paused).TotalMilliseconds:0.0} collecting memory");
            paused = GC.GetTotalPauseDuration();
        }

        report.Add($"first frame {times[0]:0.0} ms");
        var sorted = times.Skip(1).Order().ToArray();
        report.Add($"{sorted.Length} frames at 1920 x 1080: middle {sorted[sorted.Length / 2]:0.00} ms, 99 of 100 under {sorted[sorted.Length * 99 / 100]:0.00} ms, over 16 ms: {sorted.Count(x => x > 16)}, longest {sorted[^1]:0.0} ms");
        report.AddRange(slow.Take(12));
        using var me = Process.GetCurrentProcess();
        report.Add($"memory {me.WorkingSet64 / 1048576} MB");
        return report;
    }

    public static float HeightAt(SceneLand[] all, float x, float y)
    {
        foreach (var land in all)
        {
            var (across, down) = ((x - land.At.X) * 48, (land.At.Y - y) * 48);
            if (land.Heights!.GroundAt(across, down) is var high && !float.IsNaN(high)) return high / 48;
        }

        return 0;
    }

    private static SceneLand Read(string path, TerrainImage grass, RockTexture[] kinds)
    {
        var place = Path.GetFileNameWithoutExtension(path).Split('_').Select(int.Parse).ToArray();
        using var file = new BinaryReader(File.OpenRead(path));
        var (columns, rows, coverColumns, coverRows) = (file.ReadInt32(), file.ReadInt32(), file.ReadInt32(), file.ReadInt32());
        var levels = new float[columns * rows];
        file.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(levels.AsSpan()));
        var (rock, shade) = (file.ReadBytes(coverColumns * coverRows), file.ReadBytes(coverColumns * coverRows));
        var cover = new byte[rock.Length * 4];
        for (var i = 0; i < rock.Length; i++) (cover[i * 4], cover[(i * 4) + 1], cover[(i * 4) + 3]) = (rock[i], shade[i], 255);
        return new SceneLand
        {
            Heights = new TerrainHeights(columns, rows, levels, Step, Step, Level), Ground = new TerrainImage(grass.Width, grass.Height, [.. grass.Pixels]), At = new Vector3(place[0] * MapTiles, -place[1] * MapTiles, 0),
            Rock = new RockSurface(kinds, new TerrainImage(coverColumns, coverRows, cover)) { PixelsPerMetre = 48.3193f, OriginX = place[0] * MapTiles * 48, OriginY = place[1] * MapTiles * 48 }
        };
    }
}
