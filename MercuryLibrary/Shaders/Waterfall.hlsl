// Waterfall: the pixel shader behind MercuryLibrary.ImageComponents.Waterfall. Compile it with build_shaders.bat, which
// writes Waterfall.bin next to it (the library embeds the .bin, not this file).
//
// Input 0 is the scene drawn so far: the rock wall the water falls down. The sheet is drawn over it: the wet rock seen
// through the water and bent by it, light running down in streaks, a glassy lip where it curls over the edge, ragged
// sides, thin places where the rock shows through, and a ragged foot that fades into the water below.

#define D2D_INPUT_COUNT 1
#define D2D_INPUT0_COMPLEX
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"

float Time;

// the falls' top left corner on the scene, how many scene pixels one map pixel is, and its size in map pixels
float2 Origin;
float PixelScale;
float2 Size;

// how fast the water comes down (map pixels a second), how tall the glassy lip and the churning foot are (map pixels)
float Speed;
float Lip;
float Foot;

// the rock behind multiplied by SheetColor, StreakColor added in the streaks, all by Strength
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

    // the sides: ragged, wavering as the water comes down, spreading a little as it falls
    float waver = (noise(float2(y / 12.0 - Time * Speed / 26.0, Seed)) - 0.5) * (3.0 + 6.0 * fall);
    float spread = fall * fall * 5.0;
    float side = min(x + spread + waver, width + spread - x - waver * 0.7);
    float body = smoothstep(0.0, 3.5, side);
    if (body <= 0.0 || y < 0.0 || y > height) return here;

    // streaks of light running down, longer and faster lower down where the water has picked up speed. Two copies half
    // a cycle apart, each starting over (somewhere new) while the other is showing, so the numbers stay small however
    // long it runs. At the middle of the drop the water moves at Speed
    float g = fallen(y);
    float rate = Speed * 20.0 / fallen(height * 0.5);
    float cycle = 2.0;
    float t0 = frac(Time / cycle);
    float t1 = frac(Time / cycle + 0.5);
    float3 a = sheet(p + floor(Time / cycle) * float2(37.1, 0.0), g, t0 * cycle * rate);
    float3 b = sheet(p + floor(Time / cycle + 0.5) * float2(23.7, 0.0) + float2(300.0, 0.0), g, t1 * cycle * rate);
    float3 mixed = lerp(a, b, abs(1.0 - 2.0 * t0));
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

    // the lip: smooth and glassy where it curls over the edge, catching a band of light
    float lip = 1.0 - smoothstep(0.0, Lip, y);
    float shine = 0.6 + 0.4 * sin(p.x * 0.33 + Time * 1.7 + noise(float2(p.x / 6.0, Time)) * 2.0);
    col = lerp(col, behind * SheetColor * 1.2 + StreakColor * 0.4 * shine, lip * 0.85);

    // how much of the sheet there is: whole at the lip, broken lower down, and fading out over the foot into the water
    // below, along a ragged line that comes and goes with the falling streaks
    float alpha = body * lerp(0.35 + 0.65 * thick, 1.0, lip);
    float ragged = (noise(float2(p.x / 4.0, Time * 2.0)) - 0.5) * Foot * 0.5 + (s1 - 0.5) * Foot * 0.4;
    alpha *= 1.0 - smoothstep(height - Foot, height - Foot * 0.15, y + ragged);

    return float4(lerp(here.rgb, col, saturate(alpha * Strength)), here.a);
}
