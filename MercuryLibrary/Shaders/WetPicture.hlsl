// A picture still wet from water that went down round it (see PictureBox.Wetness). Compile it with build_shaders.bat.
// Input 0 is the picture, input 1 how wet each of its pixels is (red).

#define D2D_INPUT_COUNT 2
#define D2D_INPUT0_SIMPLE
#define D2D_INPUT1_SIMPLE
#include "d2d1effecthelpers.hlsli"
#include "WaterBed.hlsli"

float WetDarkness;

D2D_PS_ENTRY(main)
{
    float4 here = D2DGetInput(0);
    float wet = D2DGetInput(1).r;
    if (here.a <= 0.0 || wet <= 0.0) return here;

    float3 own = here.rgb / here.a;
    return float4(lerp(own, bedLook(own) * (1.0 - WetDarkness), wet) * here.a, here.a);
}
