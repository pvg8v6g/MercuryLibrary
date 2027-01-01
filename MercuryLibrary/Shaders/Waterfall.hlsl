// Waterfall: the pixel shader behind MercuryLibrary.ImageComponents.Waterfall. Compile it with build_shaders.bat, which
// writes Waterfall.bin next to it (the library embeds the .bin, not this file).
//
// Input 0 is the scene drawn so far: the rock wall the water falls down. The sheet is drawn over it: the wet rock seen
// through the water and bent by it, light running down in streaks, a glassy lip where it curls over the edge, ragged
// sides, thin places where the rock shows through, and a ragged foot that fades into the water below.

// A 3D scene has its own inputs (SceneWaterfall.hlsl).
#ifndef IN_SCENE
#define D2D_INPUT_COUNT 1
#define D2D_INPUT0_COMPLEX
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"
#endif

float Time;

// the falls' top left corner on the scene, how many scene pixels one map pixel is, and its size in map pixels
float2 Origin;
float PixelScale;
float2 Size;

// how fast the water comes down (map pixels a second), how tall the glassy lip and the foot are, and how far above the
// edge the river starts running into it (map pixels)
float Speed;
float Lip;
float Foot;
float Approach;

// how bright the line is where the water rolls over the edge
float LipBrightness;

// the rock behind multiplied by SheetColor and StreakColor added in the streaks. Strength (0 to 1) is how much water
// comes over: how much of the edge it covers and how far down thin water gets, not how see-through it is
float3 SheetColor;
float3 StreakColor;
float Strength;
float Seed;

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

// how far down the sheet the water has come, stretched so it speeds up as it falls: scrolling this at a steady rate
// moves the pattern slowly at the lip and about four times faster at the foot, and the streaks lengthen to match
float fallen(float y)
{
    return sqrt((max(y, 0.0) + 12.0) * 40.0);
}

// one copy of the falling pattern, scrolled down by run: two layers of streaks, and the thin places
float3 sheet(float2 p, float g, float run)
{
    float c = g - run;
    float s1 = noise(float2(p.x / 2.2, c / 7.0));
    float s2 = noise(float2(p.x / 5.0 + 9.1, (c - run * 0.25) / 13.0));
    float thin = noise(float2(p.x / 8.0 + 3.3, (c + run * 0.1) / 9.0));
    return float3(s1, s2, thin);
}

// how much of the edge the water covers at x (map pixels from the falls' left side) and y: 1 inside a ribbon, 0 on dry
// rock. A full falls covers all of it; less water splits it into ribbons pouring over the low points of the edge, which
// narrow as they fall the thinner they are. The ribbons stay where they are (the edge's shape decides them), wandering a
// little as the water comes down
float cover(float x, float y, float fall)
{
    if (Strength >= 0.999) return 1.0;

    float wander = (noise(float2(y / 18.0 - Time * 0.9, Seed + 5.0)) - 0.5) * 3.0 * fall;
    float edge = noise(float2((x + wander) / 34.0, Seed)) * 0.7 + noise(float2((x + wander) / 11.0, Seed + 9.3)) * 0.3;
    float threshold = 1.02 - 1.3 * Strength + fall * (1.0 - Strength) * 0.22;
    return smoothstep(threshold - 0.035, threshold + 0.035, edge);
}

D2D_PS_ENTRY(main)
{
    float2 scene = D2DGetScenePosition().xy;
    float4 here = D2DSampleInputAtOffset(0, float2(0, 0));
    float2 p = (scene - Origin) / PixelScale + Seed;
    float x = p.x - Seed;
    float y = p.y - Seed;
    float width = Size.x;
    float height = Size.y;
    float fall = saturate(y / height);
    if (Strength <= 0.0 || y < -Approach || y > height) return here;

    // the sides: ragged, wavering as the water comes down, spreading a little as it falls
    float waver = (noise(float2(y / 12.0 - Time * Speed / 26.0, Seed)) - 0.5) * (3.0 + 6.0 * fall) * step(0.0, y);
    float spread = fall * fall * 5.0;
    float side = min(x + spread + waver, width + spread - x - waver * 0.7);
    float body = smoothstep(0.0, 3.5, side) * cover(x, max(y, 0.0), fall);
    if (body <= 0.0) return here;

    // the edge isn't a straight line: it wanders a little, and the water bulges down over it most where it pours
    float lipLine = (noise(float2(x / 9.0, Seed + 2.0)) - 0.5) * 3.0 + body * 2.0;

    // above the edge: the river's surface running into the falls, smoother and faster as it reaches the edge (the
    // tongue), drawn over the river where the water pours
    float cycle = 2.0;
    float t0 = frac(Time / cycle);
    float t1 = frac(Time / cycle + 0.5);
    float w = abs(1.0 - 2.0 * t0);
    if (y < lipLine)
    {
        float tongueRate = Speed * 0.35;
        float ta = noise(float2(p.x / 2.6 + floor(Time / cycle) * 7.3, (p.y - t0 * cycle * tongueRate) / 10.0));
        float tb = noise(float2(p.x / 2.6 + floor(Time / cycle + 0.5) * 4.1 + 50.0, (p.y - t1 * cycle * tongueRate) / 10.0));
        float glide = lerp(ta, tb, w);
        float3 river = D2DSampleInputAtOffset(0, float2(0.0, (glide - 0.5) * 1.2 * PixelScale)).rgb;
        float near = smoothstep(-Approach, lipLine, y);
        float3 tongue = river * 1.08 + StreakColor * 0.35 * smoothstep(0.5, 0.9, glide) * near;

        // the bright line where it rolls over, feathering softly up into the river
        float before = y - lipLine;
        float rising = exp(-(before * before) / (2.0 * 3.2 * 3.2));
        tongue += StreakColor * LipBrightness * rising;
        return float4(lerp(here.rgb, tongue, body * max(near * 0.85, rising)), here.a);
    }

    // streaks of light running down, longer and faster lower down where the water has picked up speed. Two copies half
    // a cycle apart, each starting over (somewhere new) while the other is showing, so the numbers stay small however
    // long it runs. At the middle of the drop the water moves at Speed
    float g = fallen(y);
    float rate = Speed * 20.0 / fallen(height * 0.5);
    float3 a = sheet(p + floor(Time / cycle) * float2(37.1, 0.0), g, t0 * cycle * rate);
    float3 b = sheet(p + floor(Time / cycle + 0.5) * float2(23.7, 0.0) + float2(300.0, 0.0), g, t1 * cycle * rate);
    float3 mixed = lerp(a, b, w);
    float s1 = mixed.x;
    float s2 = mixed.y;
    float streak = s1 * 0.6 + s2 * 0.4;

    // thin places where the rock shows through, more of them toward the bottom as the sheet breaks up
    float thick = smoothstep(0.2, 0.55, mixed.z + 0.3 - fall * 0.35);

    // the rock behind, wet and bent by the sheet
    float2 bend = float2((s1 - 0.5) * 1.6, (s2 - 0.5) * 2.4) * PixelScale;
    float3 behind = D2DSampleInputAtOffset(0, bend).rgb;
    float3 col = behind * SheetColor;
    col += StreakColor * smoothstep(0.42, 0.9, streak) * (0.45 + 0.8 * fall);

    // the lip: smooth and glassy where it curls over the edge, with a bright line where it rolls over
    float over = y - lipLine;
    float lip = 1.0 - smoothstep(0.0, Lip, over);
    float shine = 0.6 + 0.4 * sin(p.x * 0.33 + Time * 1.7 + noise(float2(p.x / 6.0, Time)) * 2.0);
    col = lerp(col, behind * SheetColor * 1.2 + StreakColor * 0.4 * shine, lip * 0.85);
    col += StreakColor * LipBrightness * exp(-(over * over) / (2.0 * 1.8 * 1.8));

    // how much of the sheet there is: whole at the lip, broken lower down
    float alpha = body * lerp(0.35 + 0.65 * thick, 1.0, lip);

    // and it fades out over the foot into the water below, along a ragged line that comes and goes with the streaks
    float ragged = (noise(float2(p.x / 4.0, Time * 2.0)) - 0.5) * Foot * 0.5 + (s1 - 0.5) * Foot * 0.4;
    alpha *= 1.0 - smoothstep(height - Foot, height - Foot * 0.15, y + ragged);

    return float4(lerp(here.rgb, col, saturate(alpha)), here.a);
}
