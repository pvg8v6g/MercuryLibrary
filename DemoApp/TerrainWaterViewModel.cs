using System.Collections.ObjectModel;
using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Windows.Foundation;

namespace DemoApp;

/// <summary>
/// Water filling real terrain: a gorge from a pre-rendered island, with the ground's height under every pixel
/// (terrain_height.png, see SceneHeights). One water region covers the gorge; wherever the level is above the ground
/// there's water, so raising it climbs the real banks and lowering it pulls back down the real slopes, leaving a wet band
/// that dries. Heights are in map levels: ordinary ground is 0, the gorge's floor about 0.13 and its banks 1.
/// </summary>
public class TerrainWaterViewModel : PropertyChangedUpdater
{
    private const float Scale = 1.0f;
    private const float StartLevel = 0.624f;

    private readonly Water _water = new()
    {
        Width = 1008,
        Height = 1008,
        ScaleX = Scale,
        ScaleY = Scale,
        Style = WaterStyle.ClearRiver,
        Regions = [Box]
    };

    private SceneHeights? _heights;

    private static readonly WaterRegion Box = new(new Rect(280, 0, 470, 1008), 0.125f, 1.0f, new Vector2(0, 30), 40, "River");

    // the same region with a shape: its bottom cut off on a slant, so the water stops along the cut
    private static readonly WaterRegion Cut = Box with
    {
        Outline = [new(280, 0), new(750, 0), new(750, 420), new(280, 700)]
    };

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public WaterBodyModel River { get; }

    public TerrainWaterViewModel()
    {
        River = new WaterBodyModel(_water, "River", "River", 0.2, 0.95, () => Seconds);
        River.Level = StartLevel;
    }

    public double Seconds
    {
        get;
        set => SetField(ref field, value);
    } = 6;

    // the water area given a shape: the river ends along a slanted cut across the gorge
    public bool Shaped
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.Regions = [value ? Cut : Box];
        }
    }

    // with the heights the water fills the real gorge; without them it's the region's own sloping floor, as before
    public bool UseHeights
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.Heights = value ? _heights : null;
        }
    } = true;

    // the pictures, then the heights read from their file
    public async Task LoadAsync()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/terrain_ground.png", ScaleX = Scale, ScaleY = Scale });
        Sprites.Add(_water);
        Sprites.Add(new PictureBox { ImagePath = "Graphics/terrain_above.png", ScaleX = Scale, ScaleY = Scale });
        Sprites.Add(_water.Spray);

        _heights = await SceneHeights.LoadAsync("Graphics/terrain_height.png");
        if (UseHeights) _water.Heights = _heights;
        _water.DryOut();
    }
}
