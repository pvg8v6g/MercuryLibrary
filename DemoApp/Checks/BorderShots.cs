using System.Diagnostics;
using System.Numerics;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;

namespace DemoApp.Checks;

/// <summary>Four joined maps next to the same land in one piece. They should look the same, the borders too.</summary>
internal static class BorderShots
{
    public static async Task<List<string>> RunAsync(string assets, string lands, string to)
    {
        var report = new List<string>();
        var grass = SceneShots.Repeated((await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!, 4);
        RockTexture[] kinds = [new((await TerrainImage.LoadAsync(Path.Combine(assets, "rock.png")))!)];
        SceneLand[] four = [.. new[] { "0_0", "1_0", "0_1", "1_1" }.Select(x => LandShots.Read(Path.Combine(lands, x + ".land"), grass, kinds))];
        var scene = new Scene();
        foreach (var (name, pieces) in new[] { ("joined", four), ("whole", [Whole(four, kinds)]) })
        {
            scene.Lands.Set(pieces);
            foreach (var land in pieces) (land.Ground, land.Surface) = (null, new GroundSurface([(await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!], []));
            using var renderer = new SceneRenderer();
            foreach (var (spot, x, y, tall) in new[] { ("west", 12f, -22f, 9f), ("middle", 21, -24, 9), ("east", 30, -22, 9), ("near", 21, -21, 3), ("front", 21, -30, 9), ("all", 21, -21, 40) })
            {
                scene.Camera = new SceneCamera(new Vector3(x, y, LandShots.HeightAt(four, x, y)), tall);
                await SceneShots.SaveAsync(renderer, scene, 1600, 900, Path.Combine(to, $"{spot}_{name}.png"));
            }
        }

        // a stroke in the middle of a map leaves its neighbours alone, one at the border remakes the map next door
        scene.Lands.Set(four);
        scene.Camera = new SceneCamera(new Vector3(21, -21, 0), 30);
        using var painted = new SceneRenderer();
        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1600, 900, 96);
        for (var i = 0; i < 40; i++) Draw();
        foreach (var (name, x, y) in new[] { ("in the middle of a map", 10f, 10f), ("at its border", 20.7f, 10f) })
        {
            var heights = four[0].Heights!;
            var before = target.GetPixelBytes();
            var levels = new float[heights.Columns * heights.Rows];
            for (var i = 0; i < levels.Length; i++)
            {
                var (column, row) = (i % heights.Columns, i / heights.Columns);
                levels[i] = heights[column, row] + (0.1f * Math.Clamp(1 - (Vector2.Distance(new Vector2(column, row) * 2 / 48, new Vector2(x, y)) * 2), 0, 1));
            }

            four[0].Heights = new TerrainHeights(heights.Columns, heights.Rows, levels, heights.ColumnSpacing, heights.RowSpacing, heights.UnitHeight);
            var watch = Stopwatch.StartNew();
            var (first, last, frames) = (0.0, 0.0, 0);
            while (watch.ElapsedMilliseconds < 700)
            {
                Draw();
                frames++;
                var now = target.GetPixelBytes();
                if (now.AsSpan().SequenceEqual(before)) continue;

                (first, last, before) = (first == 0 ? watch.Elapsed.TotalMilliseconds : first, watch.Elapsed.TotalMilliseconds, now);
            }

            report.Add($"a change {name} shows after {first:0} ms, and the last of it after {last:0} ms");
        }

        return report;

        void Draw()
        {
            painted.Draw(target.Device, target, scene, 0);
            Thread.Sleep(5);
        }
    }

    private static SceneLand Whole(SceneLand[] four, RockTexture[] kinds)
    {
        var (one, cover) = (four[0].Heights!, four[0].Rock!.Cover);
        var (columns, rows) = ((one.Columns * 2) - 1, (one.Rows * 2) - 1);
        var levels = new float[columns * rows];
        for (var i = 0; i < levels.Length; i++)
        {
            var (column, row) = (i % columns, i / columns);
            var (right, low) = (column >= one.Columns ? 1 : 0, row >= one.Rows ? 1 : 0);
            levels[i] = four[right + (low * 2)].Heights![column - (right * (one.Columns - 1)), row - (low * (one.Rows - 1))];
        }

        var covers = new byte[cover.Width * cover.Height * 16];
        for (var y = 0; y < cover.Height * 2; y++)
        for (var k = 0; k < 2; k++)
        {
            var from = four[k + (y >= cover.Height ? 2 : 0)].Rock!.Cover;
            from.Pixels.AsSpan(y % cover.Height * cover.Width * 4, cover.Width * 4).CopyTo(covers.AsSpan(((y * 2) + k) * cover.Width * 4));
        }

        return new SceneLand
        {
            Heights = new TerrainHeights(columns, rows, levels, one.ColumnSpacing, one.RowSpacing, one.UnitHeight),
            Rock = new RockSurface(kinds, new TerrainImage(cover.Width * 2, cover.Height * 2, covers)) { PixelsPerMetre = 48.3193f }
        };
    }
}
