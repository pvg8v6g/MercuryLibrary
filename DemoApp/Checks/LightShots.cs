using System.Diagnostics;
using System.Numerics;
using MercuryLibrary.CanvasComponents;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.SceneComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;
using Windows.Foundation;
using Windows.UI;

namespace DemoApp.Checks;

/// <summary>Lamps at night, the sun through the day, fog and smoke, and a waterfall.</summary>
internal static class LightShots
{
    private static readonly Color Night = Color.FromArgb(255, 62, 74, 128);

    public static async Task<List<string>> RunAsync(string game, string assets, string to)
    {
        var report = new List<string>();
        var grass = SceneShots.Repeated((await TerrainImage.LoadAsync(Path.Combine(assets, "grass.png")))!, 4);
        var rock = (await TerrainImage.LoadAsync(Path.Combine(assets, "rock.png")))!;
        Dictionary<string, LoadedModel> kinds = [];
        foreach (var name in new[] { "oak", "boulder", "farmhouse", "barrels", "tavren" }) kinds[name] = await SceneShots.LoadAsync(game, name);

        // a camp before a house, with high ground to the left
        var scene = new Scene { Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 11.8125f) };
        scene.Lands.Add(Ground(grass, rock));
        foreach (var (name, x, y, turn, size) in new[] { ("farmhouse", 3.5f, 4.5f, 0f, 1f), ("oak", -1.6f, 2.6f, 40, 1), ("oak", 9, 1, 200, 1), ("boulder", 1.6f, -2.2f, 30, 0.8f), ("barrels", 2.2f, 1.2f, 0, 1), ("oak", 6.5f, -4.5f, 90, 1) })
            scene.Models.Add(new SceneModel(kinds[name]) { At = new Vector3(x, y, 0), Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn * MathF.PI / 180), Size = size });
        var stand = MotionFile.Load(Path.Combine(game, "Motions", "tavren_stand.motion"));
        var body = new SceneModel(kinds["tavren"]) { IsSeenThrough = true, Motions = [new MotionLayer(stand, 0)], At = new Vector3(-0.4f, -1.2f, 0) };
        var other = new SceneModel(kinds["tavren"]) { IsSeenThrough = true, Motions = [new MotionLayer(stand, 0.4f)], At = new Vector3(-2.2f, -3.2f, 0), Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 2.5f) };
        scene.Models.AddRange([body, other]);

        SceneLight fire = new(new PointLight { Radius = 260, Color = Color.FromArgb(255, 255, 170, 90), Intensity = 1.1f }) { At = new Vector3(-0.8f, -2.4f, 0.6f) };
        SceneLight lamp = new(new PointLight { Radius = 200, Color = Color.FromArgb(255, 255, 214, 150) }) { At = new Vector3(3.5f, 1.4f, 1.7f) };
        SceneLight crystal = new(new PointLight { Radius = 150, Color = Color.FromArgb(255, 110, 190, 255) }) { At = new Vector3(-6.2f, -1.6f, 0.5f) };
        SceneLight beam = new(new PointLight { Radius = 280, Color = Color.FromArgb(255, 255, 240, 200), ConeWidth = 50, ConeDirection = 20 }) { At = new Vector3(-9, -4, 1) };
        using var renderer = new SceneRenderer();
        var evening = SceneSun.Usual with { Strength = 0 };

        await Save("day");
        scene.Darkness = new LightMap { Ambient = Night, Glow = 0.2f };
        scene.Sun = evening;
        await Save("night");
        scene.Lights.Set([fire, lamp, crystal, beam]);
        await Save("lamps");
        scene.Camera = new SceneCamera(new Vector3(-0.8f, -1.6f, 0.6f), 5);
        await Save("fire_near");
        scene.Camera = new SceneCamera(new Vector3(-6, -1, 0.7f), 6);
        await Save("crystal_near");
        scene.Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 11.8125f);
        scene.Darkness = null;
        await Save("lamps_undarkened");
        scene.Darkness = new LightMap { Ambient = Night, Glow = 0.2f };
        scene.Fog = new Fog { Density = 0.5f };
        scene.Cards.Add(new SceneCard(new Smoke { Looping = true, Age = 3, PuffSize = 40, Radius = 10, Rise = 110, Drift = 30, Color = Color.FromArgb(255, 150, 150, 155) }, new Rect(-90, -220, 200, 260)) { At = fire.At });
        await Save("fog_smoke");
        scene.Camera = new SceneCamera(new Vector3(-0.8f, -1.6f, 0.9f), 5);
        scene.Fog = null;
        await Save("smoke_near");
        scene.Darkness = null;
        scene.Lights.Clear();
        await Save("smoke_day");
        scene.Darkness = new LightMap { Ambient = Night, Glow = 0.2f };

        // a street with more lamps than get everybody's shadows, and one inside the house
        scene.Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 11.8125f);
        scene.Cards.Clear();
        var inside = new SceneLight(new PointLight { Radius = 110 }) { At = new Vector3(4.5f, 4.5f, 1.2f) };
        scene.Lights.Set([.. Enumerable.Range(0, 12).Select(i => new SceneLight(new PointLight { Radius = 170, Intensity = 0.7f }) { At = new Vector3((i % 6 * 3.2f) - 8, -4.5f - (i / 6 * 1.5f), 1) }), inside]);
        await Save("street");
        scene.Lights.Set([inside]);
        await Save("inside_only");
        scene.Darkness = null;
        scene.Lights.Clear();
        scene.Cards.Clear();

        // soft shadows under the feet, one in the air and one on the steps, a balloon over a head and one picture of an animation
        scene.Sun = evening;
        scene.Camera = new SceneCamera(new Vector3(-0.8f, -1.6f, 0.9f), 6);
        var jumping = new SceneModel(kinds["tavren"]) { Motions = [new MotionLayer(stand, 0)], At = new Vector3(-3.4f, -1.4f, 0.8f), Contact = 0.45f };
        var onSteps = new SceneModel(kinds["tavren"]) { Motions = [new MotionLayer(stand, 0)], At = new Vector3(0.9f, -0.35f, 0.25f), Contact = 0.45f };
        scene.Models.AddRange([jumping, onSteps]);
        body.Contact = other.Contact = 0.45f;
        scene.Cards.Add(new SceneCard(new PictureBox { ImagePath = Path.Combine(game, "balloon.png"), Viewport = new Rect(0, 0, 48, 48) }, new Rect(-24, -48, 48, 48)) { At = body.At + new Vector3(0, 0, 1.9f), IsLit = false });
        scene.Cards.Add(new SceneCard(new PictureBox { ImagePath = Path.Combine(game, "strike.png"), Viewport = new Rect(384, 0, 192, 192), Rotate = 20 }, new Rect(-96, -96, 192, 192)) { At = other.At + new Vector3(0, 0, 0.7f), IsLit = false, Nearer = 0.5f, Softness = 0 });
        await Save("contacts");
        await Task.Delay(700);
        await Save("contacts");
        scene.Models.Remove(jumping);
        scene.Models.Remove(onSteps);
        scene.Cards.Clear();
        scene.Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 11.8125f);

        // the sun's way from where it rises to where it sets, as the game has it
        foreach (var part in new[] { 0.1f, 0.35f, 0.65f, 0.9f })
        {
            scene.Sun = SceneSun.FromShadow(180 + (180 * part), 0.3f + (1.2f * MathF.Pow(1 - MathF.Sin(MathF.PI * part), 2))) with { Strength = 0.8f };
            await Save($"sun_{part * 100:0}");
        }

        // falls over a cliff into a pool, from the front and from the side
        foreach (var (name, turn) in new[] { ("front", 0f), ("side", 0.8f) })
        {
            var (falls, pool, place) = Falls(grass, rock, turn);
            if (turn == 0) report.Add(string.Join("  ", Enumerable.Range(-6, 20).Select(i => $"{i / 10f:0.0}: {pool.SurfaceAt(0, i / 10f)?.ToString("0.00") ?? "none"}")));
            await Flow($"falls_{name}", place, [pool], [falls], new SceneCamera(new Vector3(0, -1.5f, 1), 9));
        }

        // a light on level ground seen from straight above is the flat canvas' own, pixel for pixel
        var grey = new TerrainImage(1, 1, [90, 90, 90, 255]);
        var level = new Scene { Camera = new SceneCamera(new Vector3(5, -5, 0), 10) { Tilt = 90 }, Sun = evening };
        level.Lands.Add(new SceneLand { Heights = new TerrainHeights(2, 2, [0, 0, 0, 0], 480, 480), Ground = grey });
        foreach (var (name, cone, soft) in new[] { ("round", 360f, 0.8f), ("cone", 70f, 0.4f) })
        {
            using var flat = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 480, 480, 96);
            using var deep = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 480, 480, 96);
            var point = new PointLight { GroundX = 240, GroundY = 240, Radius = 200, Intensity = 0.7f, Softness = soft, ConeWidth = cone, ConeDirection = 30 };
            level.Lights.Clear();
            renderer.Draw(flat.Device, flat, level, 0);
            SceneDrawing.Draw(point, flat, flat, 0);
            level.Lights.Set([new SceneLight(point) { At = new Vector3(5, -5, 0) }]);
            renderer.Draw(deep.Device, deep, level, 0);
            var (a, b) = (flat.GetPixelBytes(), deep.GetPixelBytes());
            report.Add($"a {name} light is at most {a.Zip(b, (x, y) => Math.Abs(x - y)).Max()} of 255 off the flat canvas' (brightest {a.Where((_, i) => i % 4 < 3).Max()}, unlit {a[0]})");
        }

        // how long it takes
        scene.Camera = new SceneCamera(new Vector3(0, 0, 0.7f), 11.8125f);
        scene.Darkness = new LightMap { Ambient = Night };
        foreach (var (name, lights, moving) in new[] { ("dark", 0, true), ("4 lights", 4, true), ("4 lights, nobody moving", 4, false), ("20 lights, 8 with shadows", 20, true) })
        {
            body.IsShown = other.IsShown = moving;
            SceneLight[] some = [fire, lamp, crystal, beam];
            scene.Lights.Set(Enumerable.Range(0, lights).Select(i => i < 4 ? some[i] : new SceneLight(new PointLight { Radius = 200 }) { At = new Vector3((i % 6 * 3) - 8, (i / 6 * 2.5f) - 4, 1) }));
            using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1920, 1080, 96);
            renderer.Draw(target.Device, target, scene, 0);
            _ = target.GetPixelBytes(0, 0, 1, 1);
            var (times, own) = (new List<double>(), new List<double>());
            for (var i = 0; i < 200; i++)
            {
                var watch = Stopwatch.StartNew();
                renderer.Draw(target.Device, target, scene, i / 60.0);
                own.Add(watch.Elapsed.TotalMilliseconds);
                _ = target.GetPixelBytes(0, 0, 1, 1);
                times.Add(watch.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            own.Sort();
            report.Add($"{name}: {times[100]:0.0} ms a frame in the middle, of them {own[100]:0.0} on the processor, 99 of 100 under {times[198]:0.0}");
        }

        return report;

        Task Save(string name) => SceneShots.SaveAsync(renderer, scene, 1600, 900, Path.Combine(to, name + ".png"), 1);

        async Task Flow(string name, SceneLand land, SceneWater[] waters, SceneWaterfall[] falls, SceneCamera camera)
        {
            var place = new Scene { Camera = camera };
            place.Lands.Add(land);
            place.Waters.AddRange(waters);
            place.Waterfalls.AddRange(falls);
            using var drawer = new SceneRenderer();
            using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 1600, 900, 96);
            for (var i = 0; i <= 150; i++)
            {
                if (i == 138) waters[0].Splash(2.6f, -4.2f, 2);
                drawer.Draw(target.Device, target, place, i / 30.0);
            }

            await target.SaveAsync(Path.Combine(to, name + ".png"));

            // the same falls on a flat canvas
            if (name == "falls_front")
            {
                falls[0].IsShown = false;
                drawer.Draw(target.Device, target, place, 5.03);
                var (from, other) = (camera.ToPicture(falls[0].Left, 1600, 900), camera.ToPicture(falls[0].Right, 1600, 900));
                var scale = 900 / camera.Tall / 48;
                var flat = new Waterfall { X = (int) from.X, Y = (int) from.Y, ScaleX = scale, ScaleY = scale, Width = (other.X - from.X) / scale, Height = (falls[0].Drop * 48 * 0.866f) + 14 };
                var mist = flat.Mist;
                (mist.PuffSize, mist.Radius, mist.Rise) = (mist.PuffSize * scale, mist.Radius * scale, mist.Rise * scale);
                SceneDrawing.Draw(flat, target, target, 5);
                SceneDrawing.Draw(mist, target, target, 5);
                await target.SaveAsync(Path.Combine(to, name + "_flat.png"));
                falls[0].IsShown = true;
            }

            (falls[0].Falls.Strength, falls[0].Falls.Mist.Density) = (0.45f, 0.35f);
            for (var i = 151; i < 155; i++) drawer.Draw(target.Device, target, place, i / 30.0);
            await target.SaveAsync(Path.Combine(to, name + "_less.png"));
            (falls[0].Falls.Strength, falls[0].Falls.Mist.Density) = (1, 0.1f);
            place.Darkness = new LightMap { Ambient = Night };
            place.Lights.Set([new SceneLight(new PointLight { Radius = 260 }) { At = new Vector3(3, -3.4f, 1.2f) }]);
            for (var i = 151; i < 155; i++) drawer.Draw(target.Device, target, place, i / 30.0);
            await target.SaveAsync(Path.Combine(to, name + "_night.png"));
        }
    }

    private static SceneLand Ground(TerrainImage grass, TerrainImage rock) => Made(grass, rock, (x, y) =>
        1.6f * Math.Clamp(0.5f + (MathF.Min(-4.2f - x + (0.12f * MathF.Sin(y * 4)), y + 0.5f + (0.1f * MathF.Sin(x * 5))) * 3), 0, 1));

    // a river on high ground that runs over its edge
    private static (SceneWaterfall Falls, SceneWater Pool, SceneLand Land) Falls(TerrainImage grass, TerrainImage rock, float turn)
    {
        var (c, s) = (MathF.Cos(turn), MathF.Sin(turn));
        var land = Made(grass, rock, (x, y) =>
        {
            var (along, back) = ((x * c) + (y * s), (-x * s) + (y * c));
            var high = 2.6f * Math.Clamp(0.5f + ((back - (0.1f * MathF.Sin(along * 4))) * 4), 0, 1);
            var bed = -0.5f * Math.Clamp((1.6f - MathF.Abs(along)) * 2, 0, 1) * (back > -0.3f ? 1 : 0);
            var pool = -1.1f * Math.Clamp((3.8f - new Vector2(along, (back + 2) * 1.5f).Length()) * 1.2f, 0, 1) * Math.Clamp(-back * 4, 0, 1);
            return high + bed + pool;
        });
        var water = new SceneWater(new Water()) { At = land.At, TilesPerLevel = 1 };
        var size = 20 * 48;
        water.SetRegions([Region("river", 1.6f, -0.14f, 9, 1.9f, 2.6f, new Vector2(0, 60)), Region("pool", 7, -7, -0.14f, -1.2f, 0.1f, Vector2.Zero)], size, size);
        water.Water.SetLevel("river", 2.45f);
        water.Water.SetLevel("pool", -0.15f);
        water.SetGround(land.Heights!);
        var (edge, side) = (new Vector3(-s * -0.14f, c * -0.14f, 2.45f), new Vector3(c, s, 0) * 1.6f);
        return (new SceneWaterfall(new Waterfall()) { Left = edge - side, Right = edge + side, Drop = 2.6f, Into = water }, water, land);

        // a box along the edge, from one distance behind it to another
        WaterRegion Region(string name, float wide, float from, float to, float floor, float bank, Vector2 flow)
        {
            Vector2[] corners = [Spot(-wide, from), Spot(wide, from), Spot(wide, to), Spot(-wide, to)];
            var (low, high) = (corners.Aggregate(Vector2.Min), corners.Aggregate(Vector2.Max));
            return new WaterRegion(new Rect(low.X, low.Y, high.X - low.X, high.Y - low.Y), floor, bank, flow, 8, name, 0, corners);
        }

        Vector2 Spot(float along, float back) => new Vector2((along * c) - (back * s) + 10, 10 - ((along * s) + (back * c))) * 48;
    }

    private static SceneLand Made(TerrainImage grass, TerrainImage rock, Func<float, float, float> high)
    {
        const int size = 241;
        const float step = 4;
        var heights = new float[size * size];
        for (var i = 0; i < heights.Length; i++) heights[i] = high((i % size * step / 48) - 10, 10 - (i / size * step / 48));
        return new SceneLand
        {
            Heights = new TerrainHeights(size, size, heights, step, step, 48), Ground = grass, At = new Vector3(-10, 10, 0),
            Rock = new RockSurface([new RockTexture(rock)], new TerrainImage(1, 1, [0, 0, 0, 255])) { PixelsPerMetre = 48, MetresPerUnit = 1, TextureSize = 3 }
        };
    }
}
