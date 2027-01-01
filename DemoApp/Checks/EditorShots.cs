using System.Diagnostics;
using System.Numerics;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;

namespace DemoApp.Checks;

/// <summary>What an editor needs of a 3D scene: a picture over the land, a brush's ring, what's under the pointer and see-through models, and how long land takes that changes with every step of a stroke.</summary>
internal static class EditorShots
{
    private const int Width = 1600, Height = 900;

    public static async Task<List<string>> RunAsync(string game, string assets, string lands, string to)
    {
        var report = new List<string>();
        var grass = SceneShots.Repeated((await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!, 4);
        RockTexture[] kinds = [new((await TerrainImage.LoadAsync(Path.Combine(assets, "rock.png")))!)];
        var scene = new Scene();
        SceneLand[] all = [.. Directory.GetFiles(lands, "*.land").Select(x => LandShots.Read(x, grass, kinds))];
        scene.Lands.Set(all);

        // a red stroke and the ring over the corner where four maps meet, and next to the high ground
        foreach (var land in all) land.Overlay = Stroke(land, new Vector2(20, -19), 3);
        scene.Brush = new SceneBrush(new Vector2(20, -19), 6);
        var tavren = await SceneShots.LoadAsync(game, "tavren");
        var tree = await SceneShots.LoadAsync(game, "oak");
        var boulder = await SceneShots.LoadAsync(game, "boulder");
        var body = new SceneModel(tavren) { IsSeenThrough = true, Motions = [new MotionLayer(MotionFile.Load(Path.Combine(game, "Motions", "tavren_walk.motion")), 0.2f)] };
        var ghost = new SceneModel(tavren) { Opacity = 0.5f, Motions = body.Motions };
        var (trunk, ghostTree, zone, second) = (new SceneModel(tree), new SceneModel(tree) { Opacity = 0.5f }, new SceneModel(Box(new Vector4(0.2f, 0.5f, 1, 1))) { Opacity = 0.35f }, new SceneModel(Box(new Vector4(1, 0.6f, 0.1f, 1))) { Opacity = 0.35f });
        scene.Models.Set([body, ghost, trunk, ghostTree, zone, second, new SceneModel(boulder) { At = On(15, -24.2f), Opacity = 1 }]);
        (body.At, ghost.At, trunk.At, ghostTree.At, zone.At, second.At) = (On(18, -22.5f), On(20, -22.5f), On(25, -22), On(28.5f, -22), On(13.5f, -24), On(15, -25));
        scene.Camera = new SceneCamera(On(20, -21), 13);
        using var renderer = new SceneRenderer();
        await SceneShots.SaveAsync(renderer, scene, Width, Height, Path.Combine(to, "editor.png"));

        // every eighth spot of the picture: where it is on the land has to be the same spot of the picture again
        var (worst, met) = (0f, 0);
        var watch = Stopwatch.StartNew();
        for (var y = 4; y < Height; y += 8)
        for (var x = 4; x < Width; x += 8)
        {
            var (from, way) = scene.Camera.FromPicture(new Vector2(x, y), Width, Height);
            if (Nearest(from, way) is not { } spot) continue;

            met++;
            worst = MathF.Max(worst, Vector2.Distance(scene.Camera.ToPicture(spot, Width, Height), new Vector2(x, y)));
            worst = MathF.Max(worst, MathF.Abs(LandShots.HeightAt(all, spot.X, spot.Y) - spot.Z));
        }

        report.Add($"land: {met} of {Height / 8 * (Width / 8)} spots met, at most {worst:0.000} pixels or tiles off, {watch.Elapsed.TotalMilliseconds * 1000 / met:0} microseconds each");

        // ground of two textures, running on from map to map
        scene.Models.Set([]);
        scene.Brush = null;
        var one = (await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!;
        var two = (await TerrainImage.LoadAsync(Path.Combine(assets, "dirt.png")))!;
        TerrainImage[] textures = [one, two];
        foreach (var land in all)
        {
            var shares = Shares(land);
            land.Overlay = null;
            land.Surface = new GroundSurface(textures, [shares]) { RepeatSize = 5.25f };
        }

        await SceneShots.SaveAsync(renderer, scene, Width, Height, Path.Combine(to, "textures.png"));
        scene.Camera = new SceneCamera(On(20, -21), 4);
        await SceneShots.SaveAsync(renderer, scene, Width, Height, Path.Combine(to, "textures_near.png"));
        scene.Camera = new SceneCamera(On(20, -21), 13);
        foreach (var land in all) land.Surface = null;

        // the models against the picture of each one alone in front of nothing
        scene.Lands.Set([]);
        (scene.Brush, scene.LineWidth) = (null, 0);
        foreach (var (name, model) in new[] { ("tree", trunk), ("body", body), ("zone", zone), ("tree stretched and leaning", trunk), ("body stretched and leaning", body) })
        {
            if (name.Contains("leaning")) model.Shape = Matrix4x4.CreateScale(0.8f, 1.7f, 1.1f) * new Matrix4x4(1, 0, 0, 0, 0, 1, 0.3f, 0, 0, 0, 1, 0, 0, 0, 0, 1);
            (model.Opacity, model.IsSeenThrough) = (1, false);
            scene.Models.Set([model]);
            using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), Width, Height, 96);
            renderer.Draw(target.Device, target, scene, 0);
            renderer.Draw(target.Device, target, scene, 0);
            var pixels = target.GetPixelBytes();
            var (right, wrong, own) = (0, 0, 0);
            watch.Restart();
            for (var y = 1; y < Height; y += 3)
            for (var x = 1; x < Width; x += 3)
            {
                var (from, way) = scene.Camera.FromPicture(new Vector2(x + 0.5f, y + 0.5f), Width, Height);
                var i = ((y * Width) + x) * 4;
                var isThere = pixels[i] + pixels[i + 1] + pixels[i + 2] > 0;
                var isMet = model.Hit(from, way) is not null;
                if (isThere || isMet) own++;
                if (isThere && isMet) right++;
                if (isThere != isMet) wrong++;
            }

            report.Add($"{name}: {right} spots met where it shows, {wrong} of {own} differ, {watch.Elapsed.TotalMilliseconds:0} ms for {Height / 3 * (Width / 3)} lines");
        }

        // a stroke: new heights, rock and overlay with every frame, on one map and on all of Cordova's size in one piece
        scene.LineWidth = 0.0087f;
        scene.Models.Set([body]);
        scene.Lands.Set(all);
        report.Add(Paint("one map of four", renderer, scene, all[0]));
        var big = new SceneLand { Heights = new TerrainHeights(1681, 2185, Hills(1681, 2185), 6, 6, 241.6f), Ground = grass };
        scene.Lands.Set([big]);
        scene.Camera = new SceneCamera(new Vector3(60, -60, 0), 13);
        report.Add(Paint("10 x 13 maps in one piece, a sample every 6 pixels", renderer, scene, big));
        return report;

        Vector3 On(float x, float y) => new(x, y, LandShots.HeightAt(all, x, y));

        Vector3? Nearest(Vector3 from, Vector3 way) => all.Select(x => x.Hit(from, way)).Where(x => x is not null).OrderBy(x => Vector3.Distance(from, x!.Value)).FirstOrDefault();
    }

    private static string Paint(string name, SceneRenderer renderer, Scene scene, SceneLand land)
    {
        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1920, 1080, 96);
        for (var i = 0; i < 5; i++) renderer.Draw(target.Device, target, scene, 0);
        var heights = land.Heights!;
        var times = new List<double>();
        for (var i = 0; i < 90; i++)
        {
            var levels = new float[heights.Columns * heights.Rows];
            for (var row = 0; row < heights.Rows; row++)
            for (var column = 0; column < heights.Columns; column++) levels[(row * heights.Columns) + column] = heights[column, row] + 0.001f;
            heights = new TerrainHeights(heights.Columns, heights.Rows, levels, heights.ColumnSpacing, heights.RowSpacing, heights.UnitHeight);
            land.Heights = heights;
            land.Overlay = new TerrainImage(1008, 1008, new byte[1008 * 1008 * 4]);
            if (land.Rock is { } rock) land.Rock = rock with { Cover = new TerrainImage(rock.Cover.Width, rock.Cover.Height, [.. rock.Cover.Pixels]) };
            var watch = Stopwatch.StartNew();
            renderer.Draw(target.Device, target, scene, 0);
            _ = target.GetPixelBytes(0, 0, 1, 1);
            times.Add(watch.Elapsed.TotalMilliseconds);
            Thread.Sleep(Math.Max(0, 16 - (int) watch.ElapsedMilliseconds));
        }

        // and how long after a change it shows
        for (var i = 0; i < 40; i++)
        {
            renderer.Draw(target.Device, target, scene, 0);
            Thread.Sleep(10);
        }

        var before = target.GetPixelBytes();
        var late = new List<double>();
        for (var i = 1; i <= 8; i++)
        {
            var raised = new float[heights.Columns * heights.Rows];
            for (var k = 0; k < raised.Length; k++) raised[k] = heights[k % heights.Columns, k / heights.Columns] + (i % 2 * 0.2f);
            land.Heights = new TerrainHeights(heights.Columns, heights.Rows, raised, heights.ColumnSpacing, heights.RowSpacing, heights.UnitHeight);
            var watch = Stopwatch.StartNew();
            var shown = before;
            while (watch.ElapsedMilliseconds < 2000 && shown.AsSpan().SequenceEqual(before))
            {
                Thread.Sleep(1);
                renderer.Draw(target.Device, target, scene, 0);
                shown = target.GetPixelBytes();
            }

            before = shown;
            late.Add(watch.Elapsed.TotalMilliseconds);
        }

        var sorted = times.Order().ToArray();
        return $"{name}: a frame while painting takes {sorted[45]:0.0} ms, the longest {sorted[^1]:0.0} ms, a change shows after {late.Order().ElementAt(4):0} ms, memory {Process.GetCurrentProcess().WorkingSet64 / 1048576} MB";
    }

    // a path of the second texture that winds over all the maps
    private static TerrainImage Shares(SceneLand land)
    {
        const int size = 504;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var (east, south) = (land.At.X + ((x + 0.5f) * 21 / size), ((y + 0.5f) * 21 / size) - land.At.Y);
            var path = Math.Clamp((1.6f - MathF.Abs(south - 24 - (2 * MathF.Sin(east * 0.5f)))) * 2, 0, 1);
            var i = ((y * size) + x) * 4;
            (pixels[i], pixels[i + 1]) = ((byte) (255 - (255 * path)), (byte) (255 * path));
        }

        return new TerrainImage(size, size, pixels);
    }

    private static TerrainImage Stroke(SceneLand land, Vector2 at, float reach)
    {
        const int size = 504;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var spot = new Vector2(land.At.X + ((x + 0.5f) * 21 / size), land.At.Y - ((y + 0.5f) * 21 / size));
            var i = ((y * size) + x) * 4;
            pixels[i] = 220;
            pixels[i + 3] = (byte) (150 * Math.Clamp((reach - Vector2.Distance(spot, at)) * 4, 0, 1));
        }

        return new TerrainImage(size, size, pixels);
    }

    private static float[] Hills(int columns, int rows)
    {
        var values = new float[columns * rows];
        for (var i = 0; i < values.Length; i++) values[i] = MathF.Max(0, MathF.Sin(i % columns * 0.02f) * MathF.Sin(i / columns * 0.02f));
        return values;
    }

    // 3 x 2 x 1.5 tiles, standing on the ground
    private static LoadedModel Box(Vector4 colour)
    {
        List<ModelPoint> points = [];
        List<uint> corners = [];
        foreach (var (normal, right) in new[] { (Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitX, -Vector3.UnitY), (Vector3.UnitY, -Vector3.UnitX), (-Vector3.UnitY, Vector3.UnitX), (Vector3.UnitZ, Vector3.UnitX), (-Vector3.UnitZ, -Vector3.UnitX) })
        {
            var up = Vector3.Cross(normal, right);
            var first = (uint) points.Count;
            foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                points.Add(new ModelPoint(((normal + (right * x) + (up * y)) * new Vector3(1.5f, 1, 0.75f)) + new Vector3(0, 0, 0.75f), normal, new Vector4(right, 1), default));
            corners.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }

        return new LoadedModel(new ModelFile([.. points], [.. corners], [new ModelPart("Box", 0, corners.Count) { Colour = colour }]), new Dictionary<string, TerrainImage>());
    }
}
