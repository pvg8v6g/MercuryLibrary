// PointLight: the light one MercuryLibrary.ImageComponents.PointLight gives, worked out for every map pixel in a box
// round it. Compile it with build_shaders.bat, which writes PointLight.bin next to it (the library embeds the .bin, not
// this file).
//
// Input 0 is the heights of the map art in the box, lined up with the output pixel for pixel and blurred a little so a
// sudden jump in the art doesn't draw a hard line: red is the height (in units of height) times how much of the
// neighbourhood has a height, green is how much has one. Without
// heights everything is flat ground at height 0 and the light is a soft circle.
//
// The art is drawn with an orthographic camera and the ground isn't squashed, so a pixel at row y showing a surface h
// high stands on the ground at row y + h * RowsPerUnit. The light and every pixel are placed in the world that way, the
// light's reach is measured in the world (a surface far above or below the light gets less of it), and the straight
// line from a pixel to the light is walked on screen (a straight line in the world is a straight line on screen): where
// the art at a step stands higher than the line there, something is in the way and the pixel is in shadow.

#define D2D_INPUT_COUNT 1
#define D2D_INPUT0_COMPLEX
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"

// where the light shows in the box (map pixels), and its height (units)
float2 Center;
float LightHeight;

// how far it reaches (map pixels), and how much of that is its soft edge (0 hard, 1 soft all the way in)
float Radius;
float Softness;

// its colour times its brightness (and flicker), straight from the CPU
float4 Color;

float RowsPerUnit;

// 1 when the box has heights and the light casts shadows
float Shadows;

// a cone: the way it points on the ground and the cosine of half its width (-2 shines all round), with a soft edge
float2 ConeDirection;
float ConeCos;
float ConeSoftness;

// how much higher than the line something must stand to block it, and how much more to block it fully (units)
float ShadowBias;
float ShadowSoftness;

// how much softer the shadow gets for every map pixel between what casts it and the pixel it falls on (units)
float ShadowSpread;

static const int MaxSteps = 96;

// the height there (x) and whether there is one (y): the heights come blurred, red the height times how much of the
// neighbourhood has one and green how much has one
float2 HeightAt(float4 uv, float2 offset)
{
    float2 blurred = InputTexture0.SampleLevel(InputSampler0, uv.xy + (offset * uv.zw), 0).rg;
    return blurred.y > 0.05 ? float2(blurred.x / blurred.y, 1.0) : float2(0.0, 0.0);
}

D2D_PS_ENTRY(main)
{
    float2 here = D2DGetScenePosition().xy;
    float4 uv = D2DGetInputCoordinate(0);
    float2 mine = HeightAt(uv, float2(0, 0));
    float h = mine.y > 0.5 ? mine.x : LightHeight;

    // the pixel and the light in the world: across, along the ground (rows), and up (rows of height)
    float3 pixel = float3(here.x, here.y + (h * RowsPerUnit), h * RowsPerUnit);
    float3 light = float3(Center.x, Center.y + (LightHeight * RowsPerUnit), LightHeight * RowsPerUnit);
    float3 apart = pixel - light;
    float t = length(apart) / max(Radius, 0.001);
    if (t >= 1.0) return float4(0, 0, 0, 0);

    // brightest at the light, falling off to nothing at the edge of its reach
    float edge = 1.0 - smoothstep(1.0 - max(Softness, 0.01), 1.0, t);
    float amount = edge * (1.0 - (0.35 * t));

    // a cone lights only the way it points, judged on the ground
    if (ConeCos > -1.5)
    {
        float2 flat = apart.xy;
        float across = length(flat);
        float facing = across > 0.5 ? dot(flat / across, ConeDirection) : 1.0;
        amount *= smoothstep(ConeCos - ConeSoftness, ConeCos + ConeSoftness, facing);
    }

    // walk the line to the light on screen and see whether anything stands above it
    if (Shadows > 0.5 && amount > 0.0)
    {
        float2 toLight = Center - here;
        float span = length(toLight);
        int steps = (int) clamp(span / 2.0, 1.0, (float) MaxSteps);
        float lit = 1.0;
        for (int i = 1; i < steps; i++)
        {
            float s = (float) i / (float) steps;

            // the last few pixels next to the light never block it (the light can sit in front of a wall)
            if (span * (1.0 - s) < 3.0) break;

            float2 there = HeightAt(uv, toLight * s);
            if (there.y < 0.5) continue;

            float onLine = lerp(h, LightHeight, s);
            // a shadow is sharp next to what casts it and softens further away, as a flame's shadow does
            float soft = ShadowSoftness + (ShadowSpread * span * s);
            lit = min(lit, 1.0 - saturate((there.x - onLine - ShadowBias) / max(soft, 0.0001)));
            if (lit <= 0.0) break;
        }

        amount *= lit;
    }

    return Color * amount;
}
