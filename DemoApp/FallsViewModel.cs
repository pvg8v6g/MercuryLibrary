using System.Collections.ObjectModel;
using System.Numerics;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.WinUI3Components;
using Windows.Foundation;

namespace DemoApp;

/// <summary>
/// A river on the high ground runs south through rapids, over the lip of a rock wall and down into a pool, which drains
/// away east. The upper river and the pool are two bodies of water; the falls comes down over the wall between them,
/// churns the pool where it lands and throws up mist.
/// </summary>
public class FallsViewModel : PropertyChangedUpdater
{
    private readonly Water _water = new()
    {
        Width = 1008,
        Height = 720
    };

    private readonly Waterfall _falls = new()
    {
        X = 404,
        Y = 292,
        Width = 202,
        Height = 196
    };

    public ObservableCollection<PictureBox> Sprites { get; } = [];

    public Action OnLoadedAction => OnLoaded;

    public IReadOnlyList<string> Styles { get; } = [.. WaterStyle.Presets.Select(x => x.Name)];

    public string SelectedStyle
    {
        get;
        set
        {
            if (SetField(ref field, value)) _water.Style = WaterStyle.Presets.First(x => x.Name == value).Style;
        }
    } = "Sea";

    public FallsViewModel()
    {
        _falls.ChopInto = _water;
        _water.SetLevel("Upper", 0.85f);
        _water.SetLevel("Pool", -0.15f);
        BuildRegions();
    }

    // how rough the rapids above the falls are, 0 to 1: rougher water also runs faster (0 is a gentle 40 pixels a second,
    // under the speed water turns choppy at; 1 is 150)
    public double Rapids
    {
        get;
        set
        {
            if (SetField(ref field, value)) BuildRegions();
        }
    } = 1;

    // how much water comes over: 0 is dry, 1 the full falls
    public double Strength
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Strength = (float) value;
        }
    } = 1;

    public double Speed
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Speed = (float) value;
        }
    } = 150;

    // the mist: a plume of puffs rising from all along the foot of the falls
    public double MistDensity
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Mist.Density = (float) value;
        }
    } = 0.1;

    // how bright it is: 0 a grey haze to 1 white spray
    public double MistBrightness
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            var v = (byte) Math.Round(160 + (95 * value));
            _falls.Mist.Color = Windows.UI.Color.FromArgb(255, (byte) (v - 6), v, v);
        }
    } = 1;

    public double MistPuffs
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Mist.Puffs = (int) value;
        }
    } = 114;

    public double MistPuffSize
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Mist.PuffSize = (float) value;
        }
    } = 148;

    // how high a puff climbs over its life
    public double MistRise
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Mist.Rise = (float) value;
        }
    } = 75;

    // a puff's life in seconds: shorter is faster
    public double MistLife
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Mist.Duration = (float) value;
        }
    } = 8;

    // wind pushing it sideways over a puff's life (negative is left)
    public double MistDrift
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Mist.Drift = (float) value;
        }
    } = 0;

    // where it rises from: negative is up the falls, positive down into the pool
    public double MistOffsetY
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.MistOffsetY = (float) value;
        }
    } = 20;

    public double MistSpread
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.MistSpread = (float) value;
        }
    } = 1.1;

    // the falls kept inside a shape: a slanted cut down its right side, so the sheet only shows left of it
    public bool Shaped
    {
        get;
        set
        {
            if (SetField(ref field, value)) _falls.Clip = value ? [new(0, 0), new(202, 0), new(120, 196), new(0, 196)] : null;
        }
    }

    public bool ShowMist
    {
        get;
        set
        {
            if (!SetField(ref field, value)) return;
            if (value) Sprites.Insert(Sprites.IndexOf(_water.Spray), _falls.Mist);
            else Sprites.Remove(_falls.Mist);
        }
    } = true;

    private void BuildRegions()
    {
        var rough = (float) Rapids;
        var speed = 40.0f + (110.0f * rough);
        _water.Regions =
        [
            // the upper river, calm at first, then rapids above the lip; it runs on under the wall so there's no shore at the lip
            new WaterRegion(new Rect(404, 0, 202, 190), 0.35f, 1.0f, new Vector2(0, Math.Min(50.0f, speed)), 22, "Upper"),
            new WaterRegion(new Rect(404, 170, 202, 160), 0.45f, 1.0f, new Vector2(0, speed), 22, "Upper", rough),
            // the pool at the foot of the wall (it reaches under the wall too) and the stream draining it east
            new WaterRegion(new Rect(296, 400, 428, 270), -0.8f, 0.0f, new Vector2(12, 6), 50, "Pool"),
            new WaterRegion(new Rect(640, 556, 368, 98), -0.7f, 0.0f, new Vector2(70, 0), 26, "Pool")
        ];
    }

    private void OnLoaded()
    {
        if (Sprites.Count > 0) return;

        Sprites.Add(new PictureBox { ImagePath = "Graphics/falls_floor.png" });
        Sprites.Add(_water);
        Sprites.Add(new PictureBox { ImagePath = "Graphics/falls_ground.png" });
        Sprites.Add(_falls);
        Sprites.Add(_falls.Mist);
        Sprites.Add(_water.Spray);
    }
}
