// SunShadow: the shadows map art throws from the sun (or the moon), worked out from its heights. Compile it with
// build_shaders.bat, which writes SunShadow.bin next to it (the library embeds the .bin, not this file).
//
// Input 0 is the art's floor plan, lined up with the output pixel for pixel (see PointLight.hlsl): red is the tallest
// art standing on that spot of the ground, green 1 where there is some, blue the art's own height at that pixel (below
// -100 where there is no art).
//
// A pixel showing height h at row y stands on the ground at row y + h * RowsPerUnit. From there the line to the sun is
// walked across the floor plan, rising as it goes; wherever the art standing on the way is taller than the line, the
// pixel is in shadow. The sun is so far away that the line rises the same everywhere: by 1 / (Length * RowsPerUnit) of a
// unit for every map pixel, so something H units tall throws a shadow Length * H * RowsPerUnit pixels long, the same rule
// a character's sun shadow uses.

#define D2D_INPUT_COUNT 1
#define D2D_INPUT0_COMPLEX
#include "d2d1effecthelpers.hlsli"

// the way to the sun across the ground (unit length), and how much the line to it rises per map pixel (units)
float2 ToSun;
float Rise;

// the tallest art there is (units): past where the line has climbed above it, nothing can block
float Tallest;

float RowsPerUnit;

// the shadow's colour times its opacity, premultiplied
float4 Color;

static const int MaxSteps = 128;

// how much taller than the line something must stand to block the sun, and how much more to block it fully (units)
static const float Bias = 0.02;
static const float Soft = 0.06;

// the edge is tested this far either side of the line (map pixels), wider by this much for every pixel from what casts
// it, and the dark part pushed out a little past the hard edge: soft, slightly spreading edges, as a real shadow has
static const float Edge = 1.0;
static const float EdgeSpread = 0.025;
static const float Widen = 1.3;

float2 PlanAt(float4 uv, float2 offset)
{
    float2 there = InputTexture0.SampleLevel(InputSampler0, uv.xy + (offset * uv.zw), 0).rg;
    return there.y > 0.5 ? float2(there.x, 1.0) : float2(0.0, 0.0);
}

D2D_PS_ENTRY(main)
{
    float4 uv = D2DGetInputCoordinate(0);
    float own = InputTexture0.SampleLevel(InputSampler0, uv.xy, 0).b;
    if (own < -100.0 || Rise <= 0.0) return float4(0, 0, 0, 0);

    // as far as the line has to go before it's above everything
    float reach = (Tallest - own) / Rise;
    if (reach < 2.0) return float4(0, 0, 0, 0);

    float2 standsOn = float2(0.0, own * RowsPerUnit);
    float2 side = float2(-ToSun.y, ToSun.x);
    int steps = (int) clamp(reach / 1.5, 1.0, (float) MaxSteps);
    float shade = 0.0;
    for (int i = 1; i <= steps; i++)
    {
        float along = reach * ((float) i / (float) steps);

        // the pixel's own surface never shades it
        if (along < 2.0) continue;

        float onLine = own + (along * Rise);
        float spread = Edge + (EdgeSpread * along);
        float blocked = 0.0;
        for (int k = -2; k <= 2; k++)
        {
            float2 there = PlanAt(uv, standsOn + (ToSun * along) + (side * (spread * k * 0.5)));
            if (there.y < 0.5) continue;
            blocked += saturate((there.x - onLine - Bias) / Soft);
        }

        shade = max(shade, saturate((blocked / 5.0) * Widen));
        if (shade >= 1.0) break;
    }

    return Color * shade;
}
