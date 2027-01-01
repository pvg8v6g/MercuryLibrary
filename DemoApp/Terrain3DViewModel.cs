using MercuryLibrary.TerrainComponents;
using MercuryLibrary.WinUI3Components;

namespace DemoApp;

/// <summary>
/// Made-up land in 3D: rolling grass with a raised cliff-edged shelf, a peak and a river bed cut through it. It's the
/// size of one 1008 map with a height every 2 pixels, by the numbers of a map drawn at 30 degrees. The ground picture is
/// put together from the grass and rock of terrain_ground.png: rock where the land is steep, grass everywhere else.
/// </summary>
public class Terrain3DViewModel : PropertyChangedUpdater
{
    private const int MapSize = 1008;
    private const int Step = 2;
    private const int Samples = (MapSize / Step) + 1;
    private const float CameraAngle = 30;
    private const float RowsPerLevel = 209;

    // clean patches of terrain_ground.png, mirrored as they repeat so they have no seams
    private const int GrassX = 660, GrassY = 100, GrassSize = 256;
    private const int RockX = 400, RockY = 660, RockSize = 128;

    // levels a pixel of ground: steeper than this is rock
    private const float RockSlope = 0.004f;

    private readonly float[] _land = MakeLand();
    private readonly byte[] _painted = new byte[Samples * Samples * 4];
    private bool _painting;
    private TerrainImage? _picture;
    private TerrainImage? _grass;

    public TerrainHeights? Heights
    {
        get;
        private set => SetField(ref field, value);
    }

    public TerrainImage? Ground
    {
        get;
        private set => SetField(ref field, value);
    }

    public double GroundTileSize
    {
        get;
        private set => SetField(ref field, value);
    }

    public TerrainViewMode CameraMode
    {
        get;
        private set => SetField(ref field, value);
    }

    public string Help
    {
        get;
        private set => SetField(ref field, value);
    } = OrbitHelp;

    private const string OrbitHelp = "Drag to turn round the land. Drag with the right button, or with Shift held, to move over it. The wheel zooms.";
    private const string GameHelp = "Drag to move over the land. The wheel zooms.";
    private const string BrushHelp = "With a brush the left button paints the land up, and the right button turns or looks.";
    private const string WalkHelp = "Click the view, then walk with W A S D or the arrow keys, faster with Shift. Drag to look around.";

    public bool Walking
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;

            if (value) GameView = false;
            ApplyMode();
        }
    }

    public bool GameView
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;

            if (value) Walking = false;
            ApplyMode();
        }
    }

    // painting the land up by half a level
    public double BrushSize
    {
        get;
        set => SetField(ref field, value);
    }

    public string BrushText
    {
        get;
        private set => SetField(ref field, value);
    } = BrushHelp;

    // what a stroke has touched, in yellow
    public TerrainImage? Overlay
    {
        get;
        private set => SetField(ref field, value);
    }

    public TerrainBrushCommand BrushCommand => field ??= new TerrainBrushCommand(Paint);

    public double HillHeight
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyHeights();
        }
    } = 1;

    public double Shading
    {
        get;
        set => SetField(ref field, value);
    } = 1;

    public double EyeHeight
    {
        get;
        set => SetField(ref field, value);
    } = 80;

    public double WalkSpeed
    {
        get;
        set => SetField(ref field, value);
    } = 200;

    public bool TiledGrass
    {
        get;
        set
        {
            if (SetField(ref field, value)) ApplyGround();
        }
    }

    public async Task LoadAsync()
    {
        if (Heights is not null) return;

        ApplyHeights();
        if (await TerrainImage.LoadAsync("Graphics/terrain_ground.png") is not { } art) return;

        _picture = await Task.Run(() => PaintGround(art));
        _grass = Patch(art, GrassX, GrassY, GrassSize);
        ApplyGround();
    }

    private void ApplyMode()
    {
        CameraMode = Walking ? TerrainViewMode.Walk : GameView ? TerrainViewMode.Game : TerrainViewMode.Orbit;
        Help = Walking ? WalkHelp : GameView ? GameHelp : OrbitHelp;
    }

    private void Paint(TerrainBrushPoint point)
    {
        BrushText = point.OnLand ? $"{BrushHelp} Now over {point.X:0}, {point.Y:0}." : BrushHelp;
        if (point.Action is TerrainBrushAction.Pressed)
        {
            _painting = true;
            Array.Clear(_painted);
        }

        if (point.Action is TerrainBrushAction.Released)
        {
            _painting = false;
            Overlay = null;
            return;
        }

        if (!_painting || !point.OnLand) return;

        var reach = (float) BrushSize / 2 / Step;
        var (x, y) = (point.X / Step, point.Y / Step);
        for (var row = Math.Max(0, (int) (y - reach)); row <= Math.Min(Samples - 1, (int) (y + reach) + 1); row++)
        {
            for (var column = Math.Max(0, (int) (x - reach)); column <= Math.Min(Samples - 1, (int) (x + reach) + 1); column++)
            {
                var at = (row * Samples) + column;
                if (((column - x) * (column - x)) + ((row - y) * (row - y)) > reach * reach || _painted[(at * 4) + 3] > 0) continue;

                _land[at] += 0.5f;
                (_painted[at * 4], _painted[(at * 4) + 1], _painted[(at * 4) + 3]) = (255, 220, 110);
            }
        }

        Overlay = new TerrainImage(Samples, Samples, _painted);
        ApplyHeights();
    }

    private void ApplyHeights() =>
        Heights = TerrainHeights.FromTiltedMap(Samples, Samples, [.. _land.Select(x => x * (float) HillHeight)], Step, CameraAngle, RowsPerLevel);

    private void ApplyGround()
    {
        Ground = TiledGrass ? _grass : _picture;
        GroundTileSize = TiledGrass ? GrassSize * 2 : 0;
    }

    // levels, a row at a time from the north west
    private static float[] MakeLand()
    {
        var land = new float[Samples * Samples];
        for (var row = 0; row < Samples; row++)
        {
            for (var column = 0; column < Samples; column++)
            {
                var (x, y) = (column / (Samples - 1f), row / (Samples - 1f));

                // rolling ground
                var height = 0.12f * (MathF.Sin((x * 9) + (y * 3)) + MathF.Sin((y * 11) - (x * 4)));

                // a shelf one level up across the north, its edge wandering
                var edge = 0.36f + (0.05f * MathF.Sin(x * 13)) + (0.02f * MathF.Sin(x * 37));
                height += 1 - Smooth(edge - 0.015f, edge + 0.015f, y);

                // a way up onto it in the west
                height = float.Lerp(height, 1 - Smooth(0.3f, 0.75f, y), 1 - Smooth(0.1f, 0.2f, x));

                // a peak in the north east, with ridges down it
                var (dx, dy) = (x - 0.76f, y - 0.2f);
                var ridges = 1 + (0.18f * MathF.Sin(MathF.Atan2(dy, dx) * 7));
                height += 2.2f * MathF.Pow(Math.Max(0, 1 - (MathF.Sqrt((dx * dx) + (dy * dy)) / (0.19f * ridges))), 1.3f);

                // a river bed winding across the south
                var river = 0.74f + (0.06f * MathF.Sin(x * 7));
                height -= 0.6f * (1 - Smooth(0.03f, 0.075f, Math.Abs(y - river)));

                land[(row * Samples) + column] = height;
            }
        }

        return land;
    }

    private static float Smooth(float from, float to, float value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0, 1);
        return t * t * (3 - (2 * t));
    }

    // a picture the size of the map, a pixel to a map pixel
    private TerrainImage PaintGround(TerrainImage art)
    {
        var pixels = new byte[MapSize * MapSize * 4];
        Parallel.For(0, MapSize, y =>
        {
            for (var x = 0; x < MapSize; x++)
            {
                var (column, row) = (Math.Clamp(x / Step, 1, Samples - 2), Math.Clamp(y / Step, 1, Samples - 2));
                var at = (row * Samples) + column;

                // rows are squashed by the camera, so a step south is twice as much ground as a step east at 30 degrees
                var across = (_land[at + 1] - _land[at - 1]) / (2 * Step);
                var down = (_land[at + Samples] - _land[at - Samples]) / (4 * Step);
                var rock = Smooth(RockSlope * 0.7f, RockSlope * 1.3f, MathF.Sqrt((across * across) + (down * down)));

                for (var c = 0; c < 3; c++)
                {
                    var grass = art.Pixels[Source(art, GrassX, GrassY, GrassSize, x, y) + c];
                    var stone = art.Pixels[Source(art, RockX, RockY, RockSize, x, y) + c];
                    pixels[(((y * MapSize) + x) * 4) + c] = (byte) float.Lerp(grass, stone, rock);
                }

                pixels[(((y * MapSize) + x) * 4) + 3] = 255;
            }
        });
        return new TerrainImage(MapSize, MapSize, pixels);
    }

    // a patch of the art with its mirror images beside and below it, which repeats without a seam
    private static TerrainImage Patch(TerrainImage art, int left, int top, int size)
    {
        var pixels = new byte[size * size * 16];
        for (var y = 0; y < size * 2; y++)
        {
            for (var x = 0; x < size * 2; x++)
            {
                Array.Copy(art.Pixels, Source(art, left, top, size, x, y), pixels, ((y * size * 2) + x) * 4, 4);
            }
        }

        return new TerrainImage(size * 2, size * 2, pixels);
    }

    // where in the art's bytes a repeated, mirrored patch has its pixel for x, y
    private static int Source(TerrainImage art, int left, int top, int size, int x, int y) =>
        (((top + Mirror(y, size)) * art.Width) + left + Mirror(x, size)) * 4;

    private static int Mirror(int value, int size)
    {
        var at = value % (size * 2);
        return at < size ? at : (size * 2) - 1 - at;
    }
}
