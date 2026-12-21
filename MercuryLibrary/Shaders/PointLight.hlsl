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

//
// Input 1 is the floor plan of the same box: for every spot on the ground (a column and a map row), how tall the art
// standing on it is, made from the heights (a pixel showing height h at row y stands on row y + h * RowsPerUnit). It is
// not blurred: red is the height, green 1 where there is one. Blue is the art's own height at that pixel, unblurred (below
// -100 where there is none), which says exactly which spot a pixel stands on; the blurred height would put a wall's face
// a few pixels inside the wall and the wall would shadow its own face. The line to the light is walked on the plan,
// through the room, so a pillar drawn up the picture over the floor behind it blocks only what is really behind it, never
// the floor it is merely drawn over.

#define D2D_INPUT_COUNT 2
#define D2D_INPUT0_COMPLEX
#define D2D_INPUT1_COMPLEX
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

// how much the way a surface faces matters, 0 (not at all) to 1: a wall facing the light gets all of it, one turned
// away gets little. FacingWrap softens the turn, so a surface side-on to the light isn't black
float Facing;
float FacingWrap;

static const int MaxSteps = 128;

// a wall's shadow edge is tested this far either side of the line (map pixels), and wider by this much for every pixel
// between the wall and where the shadow falls; ShadowWiden pushes the dark part out a little past the hard edge
static const float ShadowEdge = 1.5;
static const float ShadowEdgeSpread = 0.06;
static const float ShadowWiden = 1.35;

// the height there (x) and whether there is one (y): the heights come blurred, red the height times how much of the
// neighbourhood has one and green how much has one
float2 HeightAt(float4 uv, float2 offset)
{
    float2 blurred = InputTexture0.SampleLevel(InputSampler0, uv.xy + (offset * uv.zw), 0).rg;
    return blurred.y > 0.05 ? float2(blurred.x / blurred.y, 1.0) : float2(0.0, 0.0);
}

// how tall the art standing on the ground spot at an offset (map pixels) from this pixel is (x), and whether any does (y)
float2 PlanAt(float4 uv, float2 offset)
{
    float2 there = InputTexture1.SampleLevel(InputSampler1, uv.xy + (offset * uv.zw), 0).rg;
    return there.y > 0.5 ? float2(there.x, 1.0) : float2(0.0, 0.0);
}

// the art's own height at an offset from this pixel, unblurred, or the fallback where there is none
float ExactAt(float4 plan, float2 offset, float fallback)
{
    float there = InputTexture1.SampleLevel(InputSampler1, plan.xy + (offset * plan.zw), 0).b;
    return there > -100.0 ? there : fallback;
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

    // the way the surface faces, from the heights round the pixel: each neighbour placed in the world the same way as
    // the pixel, and the surface through them. Flat ground faces up, a wall's face faces the camera (south), a slope
    // faces down it. Lit by how much it faces the light
    // worked out from the exact heights, not the blurred ones: the blur spreads a wall's slope onto the floor and the top
    // round it, and they'd darken as if they faced away too
    float4 planAt = D2DGetInputCoordinate(1);
    float own = ExactAt(planAt, float2(0, 0), -1000.0);
    if (Facing > 0.0 && RowsPerUnit > 0.0 && own > -100.0)
    {
        float hl = ExactAt(planAt, float2(-1, 0), own);
        float hr = ExactAt(planAt, float2(1, 0), own);
        float hu = ExactAt(planAt, float2(0, -1), own);
        float hd = ExactAt(planAt, float2(0, 1), own);
        float3 across = float3(2.0, (hr - hl) * RowsPerUnit, (hr - hl) * RowsPerUnit);
        float3 down = float3(0.0, 2.0 + ((hd - hu) * RowsPerUnit), (hd - hu) * RowsPerUnit);
        float3 n = cross(across, down);
        float size = length(n);
        if (size > 0.0001)
        {
            n /= size;
            float3 toLight = -apart;
            float distance = length(toLight);
            float facing = distance > 0.5 ? dot(n, toLight / distance) : 1.0;

            // a flame lights everything round it by distance; facing never adds light, it only takes it from a surface
            // turned away from the flame (the far side of a pillar, a wall facing away). Anything that faces the light at
            // all, the floor included, keeps all of it
            float away = saturate(-facing / max(1.0 - FacingWrap, 0.05));
            amount *= lerp(1.0, 1.0 - away, saturate(Facing));
        }
    }

    // a cone lights only the way it points, judged on the ground
    if (ConeCos > -1.5)
    {
        float2 flat = apart.xy;
        float across = length(flat);
        float facing = across > 0.5 ? dot(flat / across, ConeDirection) : 1.0;
        amount *= smoothstep(ConeCos - ConeSoftness, ConeCos + ConeSoftness, facing);
    }

    // walk the line to the light across the floor plan, from the spot this pixel stands on to the spot under the light,
    // and see whether anything standing on the way is taller than the line there
    if (Shadows > 0.5 && amount > 0.0)
    {
        float4 plan = D2DGetInputCoordinate(1);
        float exact = InputTexture1.SampleLevel(InputSampler1, plan.xy, 0).b;
        float sharp = exact > -100.0 ? exact : h;
        float2 standsOn = float2(0.0, sharp * RowsPerUnit);
        float2 toLight = light.xy - float2(here.x, here.y + (sharp * RowsPerUnit));
        float span = length(toLight);
        int steps = (int) clamp(span / 1.5, 1.0, (float) MaxSteps);
        float2 side = span > 0.001 ? float2(-toLight.y, toLight.x) / span : float2(0.0, 0.0);
        float lit = 1.0;
        for (int i = 1; i < steps; i++)
        {
            float s = (float) i / (float) steps;

            // the first and last few pixels never block it: the pixel's own surface, and a light set against a wall
            if (span * s < 3.0) continue;
            if (span * (1.0 - s) < 3.0) break;

            float onLine = lerp(sharp, LightHeight, s);
            // a shadow is sharp next to what casts it and softens further away, as a flame's shadow does: it's tested a
            // little either side of the line, wider the further the pixel is from the step, so its edges fade and it
            // spreads a little, as a flame's shadow does
            float soft = ShadowSoftness + (ShadowSpread * span * s);
            float spread = ShadowEdge + (ShadowEdgeSpread * span * s);
            float blocked = 0.0;
            float counted = 0.0;
            for (int k = -2; k <= 2; k++)
            {
                float2 there = PlanAt(plan, standsOn + (toLight * s) + (side * (spread * k * 0.5)));
                counted += 1.0;
                if (there.y < 0.5) continue;
                blocked += saturate((there.x - onLine - ShadowBias) / max(soft, 0.0001));
            }

            lit = min(lit, 1.0 - saturate((blocked / counted) * ShadowWiden));
            if (lit <= 0.0) break;
        }

        amount *= lit;
    }

    return Color * amount;
}
