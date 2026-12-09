// Water: the pixel shader behind MercuryLibrary.ImageComponents.Water. Compile it with build_shaders.bat, which writes
// Water.bin next to it (the library embeds the .bin, not this file).
//
// Input 0 is the scene drawn so far (the bed under the water, underwater props), sampled at an offset for the wobble.
// Input 1 is the water's field laid over the scene: red and green are the flow (0.5 is still), blue is the height of
// the bed. Where the water level is above the bed there's water, as deep as the difference.
//
// It runs in two stages. Stage 0 draws the water over its floor, with the ripples of light on the floor of the shallows.
// Stage 1 runs later, over the ground, and adds only the foam along the waterline, so the foam laps over the sand.

#define D2D_INPUT_COUNT 2
#define D2D_INPUT0_COMPLEX
#define D2D_INPUT1_COMPLEX
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"

// 0 the water, 1 the foam over the ground
float Stage;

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
float3 RippleColor;
float RippleStrength;
float WaveSize;
float Wobble;
float3 FoamColor;
float FoamStrength;
float FoamWidth;
float FoamReach;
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

// smooth noise with a spread of about -1 to 1 around 0, features about `size` map pixels
float field(float2 p, float size, float seed)
{
    return (noise(p / size + seed) - 0.5) * 5.0;
}

// two noise fields mixed round a circle as the clock turns, so it changes all the time and never drifts away
float turning(float2 p, float size, float seedA, float seedB, float c, float s)
{
    return field(p, size, seedA) * c + field(p, size, seedB) * s;
}

// the ripples of light on the floor of the shallows: the edges of slowly moving, warped cells, brightest where two cells
// meet, with a soft glow (the same recipe as the island's old Ripples frames)
float ripples(float2 p)
{
    float turn = Time * 6.2831853 / 5.0;
    float c = cos(turn);
    float s = sin(turn);
    float2 warp = float2(turning(p, 80.0, 11.1, 12.2, c, s), turning(p, 80.0, 13.3, 14.4, c, s)) * 7.0;
    float size = 34.0;
    float2 q = (p + warp) / size;
    float2 cell = floor(q);
    float2 f = frac(q);
    float f1 = 8.0;
    float f2 = 8.0;

    [unroll]
    for (int y = -1; y <= 1; y++)
    {
        [unroll]
        for (int x = -1; x <= 1; x++)
        {
            float2 g = float2(x, y);
            float2 id = cell + g;
            float phase = hash(id + 31.3) * 6.2831853;
            float radius = (4.0 + 4.0 * hash(id + 45.5)) / size;
            float2 spot = g + float2(hash(id), hash(id + 17.17)) + radius * float2(cos(turn + phase), sin(turn + phase));
            float d = length(spot - f);
            if (d < f1)
            {
                f2 = f1;
                f1 = d;
            }
            else if (d < f2)
            {
                f2 = d;
            }
        }
    }

    float edge = (f2 - f1) * size;
    return pow(exp(-edge / 3.2) + exp(-edge / 10.0) * 0.3, 1.3);
}

// soft froth full of small round holes, churning in place (the same recipe as the island's old Foam frames), 0 to 1
float froth(float2 p)
{
    float turn = Time * 6.2831853 / 4.0;
    float c = cos(turn);
    float s = sin(turn);
    float body = turning(p, 26.0, 1.3, 8.7, c, s);
    float holes = turning(p, 6.0, 3.1, 5.9, c, s);
    float patch = turning(p, 60.0, 2.2, 6.6, c, s);
    float v = smoothstep(-0.4, 0.9, 0.7 * body + 0.5 * patch);
    v *= 1.0 - 0.75 * smoothstep(0.2, 1.1, holes);
    float specks = smoothstep(1.6, 2.4, -holes) * 0.35 * v;
    return saturate(v * 0.8 + specks);
}

struct Surface
{
    float2 slope;
    float glint;
};

// one copy of the moving surface. Glints lie across the screen like sunlight on the old water frames, whichever way the
// water runs
Surface layer(float2 p)
{
    Surface s;

    // which way the swell tilts, about -1 to 1
    float h = swell(p);
    float e = 1.5;
    s.slope = clamp(float2(swell(p + float2(e, 0)) - h, swell(p + float2(0, e)) - h) / e * WaveSize, -1.5, 1.5);

    // short streaks of light
    float g = noise(float2(p.x / (GlintSize * GlintStretch), p.y / GlintSize)) *
              noise(float2(p.x / (GlintSize * GlintStretch * 0.7), p.y / (GlintSize * 0.8)) + 41.7);
    s.glint = smoothstep(0.56, 0.86, g);
    return s;
}

D2D_PS_ENTRY(main)
{
    float2 scene = D2DGetScenePosition().xy;
    float4 here = D2DSampleInputAtOffset(0, float2(0, 0));
    float4 field = D2DSampleInputAtOffset(1, float2(0, 0));
    float bed = BedMin + field.b * BedRange;
    float depth = Level - bed;

    // map pixels, so the pattern stays put in the world and scales with the map
    float2 p = (scene - Origin) / PixelScale;

    // the foam stage: froth along the waterline, laid over the ground so it laps onto the sand
    if (Stage > 0.5)
    {
        // how far this pixel is from the waterline, in map pixels (negative on the land side): the depth over how fast
        // the floor rises, measured across 16 map pixels so it's smooth
        float reach = 8.0 * PixelScale;
        float rx = D2DSampleInputAtOffset(1, float2(reach, 0)).b - D2DSampleInputAtOffset(1, float2(-reach, 0)).b;
        float ry = D2DSampleInputAtOffset(1, float2(0, reach)).b - D2DSampleInputAtOffset(1, float2(0, -reach)).b;
        float rise = length(float2(rx, ry)) * BedRange / 16.0;
        float fromShore = depth / max(rise, 0.0001);

        float lap = 3.0 * sin(Time * 1.3 + p.x * 0.031 + p.y * 0.017);
        float x = fromShore + lap;
        // feathered both ways: strongest right at the waterline, thinning out gently over the water and onto the land
        float fade = saturate(1.0 - x / FoamWidth);
        float band = smoothstep(-FoamReach, 0.0, x) * fade * fade;

        // none on dry ground that rises steeply: that's the end of the water's area or a wall, not a shore
        band *= depth > 0.0 ? 1.0 : 1.0 - smoothstep(0.08, 0.14, rise);
        return float4(here.rgb + FoamColor * froth(p) * band * FoamStrength, here.a);
    }

    // above the water: ground the water has just left stays dark and wet for a while
    if (depth <= 0.0)
    {
        float wet = WetDarkness * saturate((WetLevel - bed) / 0.04);
        return float4(here.rgb * (1.0 - wet), here.a);
    }

    // the flow: rivers carry the pattern downstream, still water drifts a little so it never freezes
    float2 flow = (field.rg * 2.0 - 1.0) * MaxFlow;
    float speed = length(flow);
    float2 drift = flow + float2(5.0, 1.5) * saturate(1.0 - speed / 10.0);

    // two copies a half cycle apart, each restarting while the other is showing, so the flow never smears
    float cycle = 1.0;
    float t0 = frac(Time / cycle);
    float t1 = frac(Time / cycle + 0.5);
    Surface a = layer(p - drift * t0 * cycle + floor(Time / cycle) * float2(37.1, 17.9));
    Surface b = layer(p - drift * t1 * cycle + floor(Time / cycle + 0.5) * float2(23.7, 51.3) + 300.0);
    float w = abs(1.0 - 2.0 * t0);
    float2 slope = lerp(a.slope, b.slope, w);
    float glint = lerp(a.glint, b.glint, w);

    // fast water is choppy: a steeper swell that bends the floor more (no white water)
    float rapids = smoothstep(RapidsSpeed * 0.6, RapidsSpeed * 1.5, speed);
    slope *= 1.0 + 1.5 * rapids;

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

    // then it falls away into the deep
    float deep = smoothstep(DeepStart, DeepEnd, d);
    col = lerp(col, DeepColor, saturate(Murk + (1.0 - Murk) * deep));

    // ripples of light on the floor of the shallows, bent with the floor, gone before the drop
    if (RippleStrength > 0.0)
    {
        float shallows = 1.0 - smoothstep(0.35, 0.8, d);
        col += RippleColor * ripples(p + bend / PixelScale) * shallows * RippleStrength;
    }

    // the surface's own light, laid on like the old Linear Dodge frames
    float sheen = saturate(dot(slope, float2(-0.6, -0.8)));
    col += SurfaceColor + GlintColor * saturate(glint + sheen * 0.15);

    return float4(lerp(here.rgb, col, cover), here.a);
}
