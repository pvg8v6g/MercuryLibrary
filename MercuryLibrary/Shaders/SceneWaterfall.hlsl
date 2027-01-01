// A waterfall in a 3D scene: the 2D one's own look (Waterfall.hlsl) on a sheet that stands in the world.

#define IN_SCENE

Texture2D<float4> Seen : register(t0);      // the scene without it, as it looks on the screen
SamplerState Smooth : register(s0);

cbuffer InScene : register(b1)
{
    row_major float4x4 View;
    float4 Left;                // where its edge starts
    float4 Along;               // to the other end
    float4 Nearer;              // how far towards the camera it counts as being. w: its height in map pixels for whoever's asked
    float4 Screen;              // in pixels. z: map pixels from one end of the edge to the other. w: how many rows
    float4 Rows[12];            // where each row lies from the edge. w: how far down it is in map pixels
};

static float2 SpotOnScreen, SpotInFalls;

#define D2DSampleInputAtOffset(input, offset) Seen.SampleLevel(Smooth, (SpotOnScreen + (offset)) / Screen.xy, 0)
float4 D2DGetScenePosition();
#define D2D_PS_ENTRY(name) float4 Look()
#include "Waterfall.hlsl"

float4 D2DGetScenePosition() { return float4(Origin + SpotInFalls * PixelScale, 0, 1); }

struct FallsSeen { float4 At : SV_Position; float2 InFalls : PLACE; };

// two triangles between each row and the next, a little wider than the edge for the sheet spreading as it falls
FallsSeen WaterfallVertex(uint corner : SV_VertexID)
{
    uint one = corner % 6;
    float4 row = Rows[corner / 6 + (one == 2 || one == 3 || one == 5)];
    float side = (one == 1 || one == 4 || one == 5) ? 1 + 8 / Screen.z : -8 / Screen.z;
    float3 world = Left.xyz + Along.xyz * side + row.xyz;
    FallsSeen o;
    o.InFalls = float2(side * Screen.z, row.w);
    o.At = mul(float4(world, 1), View);
    float4 near = mul(float4(world + Nearer.xyz, 1), View);
    o.At.z = near.z / near.w * o.At.w;
    return o;
}

float4 WaterfallPixel(FallsSeen i) : SV_Target
{
    SpotOnScreen = i.At.xy;
    SpotInFalls = i.InFalls;
    return float4(Look().rgb, 1);
}
