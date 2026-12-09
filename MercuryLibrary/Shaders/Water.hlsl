// Water: the pixel shader behind MercuryLibrary.ImageComponents.Water. Compile it with build_shaders.bat, which writes
// Water.bin next to it (the library embeds the .bin, not this file).
//
// Input 0 is the scene drawn so far (the bed under the water, underwater props), sampled at an offset for the wobble.
// Input 1 is the water's field laid over the scene: red and green are the flow (0.5 is still), blue is the height of
// the bed. Where the water level is above the bed there's water, as deep as the difference.

#define D2D_INPUT_COUNT 2
#define D2D_INPUT0_COMPLEX
#define D2D_INPUT1_SIMPLE
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"

// the clock, the water's surface and the line the ground is still wet up to (heights)
float Time;
float Level;
float WetLevel;

// how the field's numbers turn back into heights and speeds
float BedMin;
float BedRange;
float MaxFlow;

// where the field's top left corner is on the scene and how many scene pixels one map pixel is
float2 Origin;
float PixelScale;

// the look (see WaterStyle)
float DeepDepth;
float3 Tint;
float ShoreBrightness;
float ShoreReach;
float3 Pivot;
float BandStart;
float BandEnd;
float BandContrast;
float3 BandTint;
float DeepStart;
float DeepEnd;
float3 DeepColor;
float Murk;
float3 SurfaceColor;
float3 GlintColor;
float GlintSize;
float GlintStretch;
float CausticAmount;
float WaveSize;
float Wobble;
float3 FoamColor;
float ShoreFoam;
float FoamWidth;
float RapidsSpeed;
float WetDarkness;
float EdgeSoftness;

float hash(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// smooth value noise, 0 to 1
float noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = hash(i);
    float b = hash(i + float2(1, 0));
    float c = hash(i + float2(0, 1));
    float d = hash(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// the surface's swell at p (map pixels), 0 to 1
float swell(float2 p)
{
    return noise(p / WaveSize) * 0.65 + noise(p / (WaveSize * 0.45) + 17.3) * 0.35;
}

struct Surface
{
    float2 slope;
    float glint;
    float foam;
    float caustic;
};

// one copy of the moving surface, its glints and foam stretched along `along` (more the faster it runs)
Surface layer(float2 p, float2 along, float stretch)
{
    Surface s;

    // which way the swell tilts, about -1 to 1
    float h = swell(p);
    float e = 1.5;
    s.slope = clamp(float2(swell(p + float2(e, 0)) - h, swell(p + float2(0, e)) - h) / e * WaveSize, -1.5, 1.5);

    // short streaks of light lying along the flow (across the screen on still water)
    float2 q = float2(dot(p, along), dot(p, float2(-along.y, along.x)));
    float g = noise(float2(q.x / (GlintSize * GlintStretch * stretch), q.y / GlintSize)) *
              noise(float2(q.x / (GlintSize * GlintStretch * stretch * 0.7), q.y / (GlintSize * 0.8)) + 41.7);
    s.glint = smoothstep(0.56, 0.86, g);

    // white water, drawn out into streaks along the current
    s.foam = noise(float2(q.x / (12.0 * stretch), q.y / 9.0)) * 0.6 + noise(float2(q.x / (5.0 * stretch), q.y / 4.0) + 9.1) * 0.4;

    // bright net of light on the bed, where two ridged patterns cross
    float c1 = 1.0 - abs(noise(p / 22.0) * 2.0 - 1.0);
    float c2 = 1.0 - abs(noise(p / 15.0 + 5.5) * 2.0 - 1.0);
    s.caustic = pow(saturate(c1 * c2), 6.0);
    return s;
}

D2D_PS_ENTRY(main)
{
    float2 scene = D2DGetScenePosition().xy;
    float4 here = D2DSampleInputAtOffset(0, float2(0, 0));
    float4 field = D2DGetInput(1);
    float bed = BedMin + field.b * BedRange;
    float depth = Level - bed;

    // above the water: ground the water has just left stays dark and wet for a while
    if (depth <= 0.0)
    {
        float wet = WetDarkness * saturate((WetLevel - bed) / 0.04);
        return float4(here.rgb * (1.0 - wet), here.a);
    }

    // map pixels, so the pattern stays put in the world and scales with the map
    float2 p = (scene - Origin) / PixelScale;

    // the flow: rivers carry the pattern downstream, still water drifts a little so it never freezes
    float2 flow = (field.rg * 2.0 - 1.0) * MaxFlow;
    float speed = length(flow);
    float2 along = speed > 0.5 ? flow / speed : float2(1, 0);
    float2 drift = flow + float2(5.0, 1.5) * saturate(1.0 - speed / 10.0);

    // two copies a half cycle apart, each restarting while the other is showing, so the flow never smears
    float cycle = 3.0;
    float t0 = frac(Time / cycle);
    float t1 = frac(Time / cycle + 0.5);
    float stretch = 1.0 + speed / 45.0;
    Surface a = layer(p - drift * t0 * cycle + floor(Time / cycle) * float2(37.1, 17.9), along, stretch);
    Surface b = layer(p - drift * t1 * cycle + floor(Time / cycle + 0.5) * float2(23.7, 51.3) + 300.0, along, stretch);
    float w = abs(1.0 - 2.0 * t0);
    float2 slope = lerp(a.slope, b.slope, w);
    float glint = lerp(a.glint, b.glint, w);
    float foamNoise = lerp(a.foam, b.foam, w);
    float caustic = lerp(a.caustic, b.caustic, w);

    float cover = smoothstep(0.0, EdgeSoftness, depth);
    float d = depth / max(DeepDepth, 0.001);

    // looking through the water: the bed bends with the swell, a little more where it's deeper
    float2 bend = slope * Wobble * PixelScale * (0.4 + 0.6 * saturate(d)) * cover;
    float3 col = D2DSampleInputAtOffset(0, bend).rgb;

    // the floor: tinted, brighter in the clear shallows, then a band with more contrast before the drop
    float band = smoothstep(BandStart, BandEnd, d);
    col = Pivot + (col - Pivot) * (1.0 + BandContrast * band);
    float bright = 1.0 + (ShoreBrightness - 1.0) * (1.0 - smoothstep(0.0, ShoreReach, d));
    col = max(col, 0.0) * Tint * bright * lerp(float3(1, 1, 1), BandTint, band);
    col += col * caustic * CausticAmount * (1.0 - band);

    // then it falls away into the deep
    float deep = smoothstep(DeepStart, DeepEnd, d);
    col = lerp(col, DeepColor, saturate(Murk + (1.0 - Murk) * deep));

    // the surface's own light, laid on like the old Linear Dodge frames
    float sheen = saturate(dot(slope, float2(-0.6, -0.8)));
    col += SurfaceColor + GlintColor * saturate(glint + sheen * 0.15);

    // foam where it laps the shore and where it runs fast
    float lap = 0.75 + 0.25 * sin(Time * 1.3 + foamNoise * 4.0);
    float shore = 1.0 - smoothstep(0.0, FoamWidth * lap, depth);
    float rapids = saturate((speed - RapidsSpeed) / max(RapidsSpeed, 1.0));
    float amount = saturate(shore * ShoreFoam + rapids) * 0.75;
    float foam = smoothstep(1.0 - amount, 1.12 - amount, foamNoise);
    col = lerp(col, FoamColor, foam * 0.9);

    return float4(lerp(here.rgb, col, cover), here.a);
}
