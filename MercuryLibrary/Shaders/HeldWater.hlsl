// HeldWater: water standing inside a picture (a trough, a barrel, a fountain's basin), behind
// MercuryLibrary.ImageComponents.PictureBox.HeldWaterPath. Compile it with build_shaders.bat, which writes HeldWater.bin
// next to it (the library embeds the .bin, not this file).
//
// Input 0 is the picture, cut to its viewport. Input 1 is its water image, the same size and lined up with it: water
// shows at a pixel when the water height is above red and no higher than green (both in pixels, 0 to 255), with blue
// set where water can show at all. The art pipeline makes it from the 3D model, so the front rim covers the water and
// the floor and back wall sit under it at every level.
//
// Under the water the picture is tinted like the floor under a Water (see WaterStyle), deeper toward the floor, with
// the surface's light and slow glints on top, and a thin line of light where the water meets the far wall.

#define D2D_INPUT_COUNT 2
#define D2D_INPUT0_SIMPLE
#define D2D_INPUT1_COMPLEX
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"

// the water's height (pixels above the picture's base), the clock, how many pixels count as deep (1 in WaterStyle's
// depths), and how many scene pixels one picture pixel is
float Level;
float Time;
float DeepPixels;
float PixelScale;

// the look (see WaterStyle)
float3 Tint;
float ShoreBrightness;
float ShoreReach;
float DeepStart;
float DeepEnd;
float3 DeepColor;
float Murk;
float3 SurfaceColor;
float3 GlintColor;
float GlintSize;
float GlintStretch;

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

// is there water at this water pixel, and how deep (the level above the lowest level that shows here)
bool wet(float4 w, out float depth)
{
    float lo = w.r * 255.0;
    float hi = w.g * 255.0;
    depth = Level - lo;
    return w.b > 0.5 && Level > lo && Level <= hi + 0.01;
}

D2D_PS_ENTRY(main)
{
    float4 c = D2DGetInput(0);
    float4 w = D2DGetInput(1);
    float depth;
    if (c.a <= 0.0 || !wet(w, depth)) return c;

    float3 col = c.rgb / c.a;
    float d = depth / max(DeepPixels, 1.0);

    // the floor seen through the water: tinted, brighter in the clear shallows, falling away into the deep colour
    float bright = 1.0 + (ShoreBrightness - 1.0) * (1.0 - smoothstep(-0.5 * ShoreReach, 1.5 * ShoreReach, d));
    col = col * Tint * bright;
    float deep = smoothstep(DeepStart, DeepEnd, d);
    col = lerp(col, DeepColor, saturate(Murk + (1.0 - Murk) * deep));

    // the surface's own light, and glints that drift and fade slowly, lying across like the river's
    float2 p = D2DGetScenePosition().xy / max(PixelScale, 0.001);
    float g = noise(float2((p.x + Time * 1.3) / (GlintSize * GlintStretch), p.y / GlintSize)) *
              noise(float2((p.x - Time * 0.9) / (GlintSize * GlintStretch * 0.7), p.y / (GlintSize * 0.8)) + 41.7);
    col += SurfaceColor + GlintColor * smoothstep(0.30, 0.62, g);

    // where the water meets the far wall (the pixel above is dry): a thin line of light
    float above;
    if (!wet(D2DSampleInputAtOffset(1, float2(0.0, -1.0)), above)) col += GlintColor * 0.6;

    return float4(saturate(col) * c.a, c.a);
}
