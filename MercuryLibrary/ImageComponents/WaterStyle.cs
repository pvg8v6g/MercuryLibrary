using System.Numerics;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// How a body of water looks. Colours are 0 to 1 (red, green, blue). Depths are measured against DeepDepth, so 1 is the
/// depth where the floor drops away into the dark. The floor under the water is whatever is drawn before the water (an
/// underlayment picture, underwater props), shown through the water as:
///
///   the floor, tinted (Tint), brighter in the clear shallows (ShoreBrightness, fading out by ShoreReach),
///   then a band with more contrast and its own tint (BandStart to BandEnd, BandContrast, BandTint),
///   then falling away into DeepColor (DeepStart to DeepEnd), with Murk hiding the floor even in the shallows,
///   with shoreline ripples of light on the floor of the shallows (RippleColor) and the surface's own light added on top
///   (SurfaceColor, glints in GlintColor).
/// The shoreline ripples are optional: switch them off on the water (ShowRipples) or set RippleStrength to 0.
/// </summary>
public sealed record WaterStyle
{
    #region Presets

    // the sea around the island: the plain dirt floor tinted dark sea green, clear near the beach, a greener band at
    // the shelf's edge, then black. Glints like the old Water frames
    public static WaterStyle Sea { get; } = new();

    // a clear green river or pond, the floor easy to see a long way down
    public static WaterStyle ClearRiver { get; } = new()
    {
        Tint = new Vector3(0.30f, 0.50f, 0.42f),
        ShoreBrightness = 2.0f,
        BandTint = new Vector3(0.95f, 1.10f, 0.95f),
        BandContrast = 0.6f,
        DeepStart = 1.1f,
        DeepEnd = 2.2f,
        DeepColor = new Vector3(0.02f, 0.07f, 0.06f),
        SurfaceColor = new Vector3(0.012f, 0.03f, 0.03f),
        GlintColor = new Vector3(0.20f, 0.25f, 0.24f),
        RippleStrength = 1.2f
    };

    // a still, dark pool in a cave: little light, the floor gone almost at once
    public static WaterStyle CavePool { get; } = new()
    {
        Tint = new Vector3(0.16f, 0.24f, 0.30f),
        ShoreBrightness = 1.4f,
        BandContrast = 0.3f,
        BandTint = new Vector3(0.9f, 0.95f, 1.1f),
        DeepStart = 0.5f,
        DeepEnd = 1.2f,
        DeepColor = new Vector3(0.0f, 0.01f, 0.02f),
        SurfaceColor = new Vector3(0.005f, 0.01f, 0.03f),
        GlintColor = new Vector3(0.10f, 0.14f, 0.20f),
        RippleStrength = 0.4f,
        WetDarkness = 0.25f
    };

    // a murky swamp: brown-green, the floor hidden under a hand's depth
    public static WaterStyle Swamp { get; } = new()
    {
        Tint = new Vector3(0.34f, 0.36f, 0.20f),
        ShoreBrightness = 1.3f,
        BandContrast = 0.2f,
        BandTint = new Vector3(1.0f, 1.0f, 0.85f),
        DeepStart = 0.3f,
        DeepEnd = 1.0f,
        DeepColor = new Vector3(0.07f, 0.08f, 0.03f),
        Murk = 0.45f,
        SurfaceColor = new Vector3(0.02f, 0.02f, 0.005f),
        GlintColor = new Vector3(0.12f, 0.13f, 0.08f),
        RippleStrength = 0.0f,
        Wobble = 1.5f
    };

    // the Dam: cold grey water behind stone, deep and heavy
    public static WaterStyle Dam { get; } = new()
    {
        Tint = new Vector3(0.30f, 0.36f, 0.40f),
        ShoreBrightness = 1.6f,
        BandContrast = 0.4f,
        BandTint = new Vector3(0.95f, 1.0f, 1.05f),
        DeepStart = 0.7f,
        DeepEnd = 1.6f,
        DeepColor = new Vector3(0.04f, 0.06f, 0.08f),
        Murk = 0.1f,
        SurfaceColor = new Vector3(0.02f, 0.025f, 0.035f),
        GlintColor = new Vector3(0.18f, 0.20f, 0.23f),
        RippleStrength = 0.5f
    };

    // every preset with its name, for pickers
    public static IReadOnlyList<(string Name, WaterStyle Style)> Presets { get; } =
    [
        ("Sea", Sea),
        ("Clear River", ClearRiver),
        ("Cave Pool", CavePool),
        ("Swamp", Swamp),
        ("Dam", Dam)
    ];

    #endregion

    #region Properties

    // the depth (in the water's height units) that counts as 1 below: where the floor drops away
    public float DeepDepth { get; init; } = 1.0f;

    // what the water does to the colours of everything under it, before the tint: hue, saturation, contrast, brightness
    public WaterBed Bed { get; init; } = WaterBed.None;

    // the floor's colour is multiplied by this under the water
    public Vector3 Tint { get; init; } = new(0.19f, 0.43f, 0.49f);

    // how much brighter the floor is right at the shore, easing back to plain Tint by ShoreReach
    public float ShoreBrightness { get; init; } = 2.3f;
    public float ShoreReach { get; init; } = 0.62f;

    // the shoreline ripples only reach about this many map pixels out from the waterline, so they hug the shore
    public float ShallowWidth { get; init; } = 10.0f;

    // the band before the drop: more contrast around Pivot (the floor picture's average colour) and its own tint
    public Vector3 Pivot { get; init; } = new(0.535f, 0.362f, 0.233f);
    public float BandStart { get; init; } = 0.55f;
    public float BandEnd { get; init; } = 0.78f;
    public float BandContrast { get; init; } = 0.85f;
    public Vector3 BandTint { get; init; } = new(1.0f, 1.13f, 1.0f);

    // where the floor fades into the deep colour
    public float DeepStart { get; init; } = 0.95f;
    public float DeepEnd { get; init; } = 1.6f;
    public Vector3 DeepColor { get; init; } = Vector3.Zero;

    // 0 to 1: how much of the deep colour covers even the shallows (murky water)
    public float Murk { get; init; }

    // light the surface adds everywhere, and the glints' brightest colour
    public Vector3 SurfaceColor { get; init; } = new(0.016f, 0.027f, 0.082f);
    public Vector3 GlintColor { get; init; } = new(0.18f, 0.23f, 0.27f);

    // a glint's height in map pixels, and how many times longer than tall it is
    public float GlintSize { get; init; } = 4.0f;
    public float GlintStretch { get; init; } = 2.2f;

    // the shoreline ripples: a web of light on the floor of the shallows along the shore (added light, like the old
    // Ripples frames), and how strong it is
    public Vector3 RippleColor { get; init; } = new(0.074f, 0.156f, 0.14f);
    public float RippleStrength { get; init; } = 1.0f;

    // the swell: how big one wave is and how far (map pixels) it bends the floor
    public float WaveSize { get; init; } = 44.0f;
    public float Wobble { get; init; } = 2.5f;

    // the speed (map pixels a second) water runs choppy at
    public float RapidsSpeed { get; init; } = 70.0f;

    // churned water (rapids, under a waterfall): the pale colour air in the water gives it, and how far it goes there
    public Vector3 RoughColor { get; init; } = new(0.62f, 0.76f, 0.76f);
    public float RoughStrength { get; init; } = 0.6f;

    // how dark ground the water has just left looks while it's wet (0 to 1). It has the Bed's colours too, and its own come
    // back as it dries
    public float WetDarkness { get; init; } = 0.36f;

    // how many seconds what the water leaves takes to dry: ground soaks it up, and it runs off a rock or a post much sooner
    // (a PictureBox with IsProp, or one given a Wetness)
    public float GroundDrySeconds { get; init; } = 14.0f;
    public float PropDrySeconds { get; init; } = 5.0f;

    // how deep the water is where it's fully drawn: it fades in over this depth at its edge
    public float EdgeSoftness { get; init; } = 0.03f;

    #endregion
}
