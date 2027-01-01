// The water of a 3D scene: the 2D water's own look (Water.hlsl) on a flat surface in the world. Its inputs come from the
// scene: what's been drawn so far is the bed, and how high it is there comes from the scene's depth, as a picture's own
// heights do on a flat canvas. The pattern is as big on the screen as it is there: a map pixel south shows as Flat of one.

#define IN_SCENE

Texture2D<float4> Seen : register(t0);      // the scene without its water, as it looks on the screen
Texture2D<float> Far : register(t1);        // and its depth
Texture2D<float4> Field : register(t2);     // these are the 2D water's
Texture2D<float4> Levels : register(t3);    // its alpha is the number of the body of water
Texture2D<float4> Waves : register(t4);
Texture2D<float4> Wet : register(t5);
SamplerState Smooth : register(s0);

cbuffer InScene : register(b1)
{
    row_major float4x4 View;    // the world to the screen
    row_major float4x4 Back;    // and back
    float4 Corner;              // the water's north west corner at a height of 0. w: tiles to a level
    float4 Box;                 // the body's place in the water, in map pixels: left, top, right, bottom
    float4 Sizes;               // the field's size in map pixels, and the waves'
    float2 Shift;               // where the water is in the pattern, which carries on from one water to the next
    float2 Screen;              // in pixels
    float2 South;               // which way is towards the camera on the ground
    float Flat;
    float TilesPerPixel;
    float SurfaceLevel;              // the body's level
    float Body;
    float IsProp;               // for what the water left: whether it's ground or stands on it
    float IsFloorSeen;          // whether the bed is what's in the scene, or as deep under the surface as its region says
};

static float2 SpotOnScreen;
static float2 SpotInWater;      // map pixels from the corner
static float3 SpotInWorld;

float3 Hit(float2 at)
{
    float2 uv = at / Screen;
    float4 world = mul(float4(uv.x * 2 - 1, 1 - uv.y * 2, Far.Load(int3(clamp(at, 0, Screen - 1), 0)), 1), Back);
    return world.xyz / world.w;
}

float LevelOf(float3 world) { return (world.z - Corner.z) / Corner.w; }

// whether what's seen somewhere stands in front of the water here and doesn't touch it, 0 to 1
float InFront(float3 hit, float level) { return LevelOf(hit) < level ? 0 : smoothstep(0.15, 0.3, dot(hit.xy - SpotInWorld.xy, South)); }

// the bed pulled aside by the swell, but never somebody who stands in front of the water
float4 SeenAt(float2 offset)
{
    float2 at = SpotOnScreen + offset;
    if (any(offset != 0) && InFront(Hit(at), SurfaceLevel) > 0) at = SpotOnScreen;
    return Seen.SampleLevel(Smooth, at / Screen, 0);
}

float4 GroundHere() { return float4(LevelOf(Hit(SpotOnScreen)), 0, IsFloorSeen, 1); }

float ShoreAt(float2 offset, float own, float level)
{
    float3 hit = Hit(SpotOnScreen + offset);
    return lerp(LevelOf(hit), own, InFront(hit, level));
}

float4 LevelsHere()
{
    float2 uv = SpotInWater / Sizes.xy;
    uint width, height;
    Levels.GetDimensions(width, height);
    int2 last = int2(width, height) - 1;
    float2 spot = uv * float2(width, height);

    // where two bodies meet each pixel belongs to one. The edge of them all runs where their outlines do, through the cells
    float here = Levels.Load(int3(clamp((int2) spot, 0, last), 0)).a;
    clip(here < -0.5 ? 1 : 0.25 - abs(here - Body));
    float covered = Field.SampleLevel(Smooth, uv, 0).a;
    clip(covered - 0.5);

    // and its level has nothing of the other one's in it, or a river would run dry just before it falls into a pool
    spot -= 0.5;
    int2 first = (int2) floor(spot);
    float2 part = spot - first;
    float4 sum = 0;
    float total = 0;
    [unroll] for (uint i = 0; i < 16; i++)
    {
        int2 corner = (int2) uint2(i % 4, i / 4) - 1;
        float4 level = Levels.Load(int3(clamp(first + corner, 0, last), 0));
        float2 aside = saturate(1 - abs(corner - part));
        float share = (aside.x * aside.y + 0.0001) * (abs(level.a - Body) < 0.25);
        sum += level * share;
        total += share;
    }

    // a dry pixel between two bodies, and this isn't the one it's next to
    clip(total - 0.00005);

    // the surface goes down to nothing over the cell at its edge
    return sum / total * covered;
}

#define SEEN_AT(offset) SeenAt(offset)
#define FIELD_AT(offset) Field.SampleLevel(Smooth, (SpotInWater + (offset) / PixelScale) / Sizes.xy, 0)
#define LEVELS LevelsHere()
#define WAVES_AT(offset) Waves.SampleLevel(Smooth, (SpotInWater + (offset) / PixelScale) / Sizes.zw, 0)
#define GROUND GroundHere()
#define SHORE_AT(offset, own, level) ShoreAt(offset, own, level)
#define WETNESS Wet.SampleLevel(Smooth, SpotInWater / Sizes.xy, 0).rg
#define PROP IsProp
#define PLACE (SpotInWater + Shift)
#define D2D_PS_ENTRY(name) float4 Look()
#include "Water.hlsl"

struct WaterSeen { float4 At : SV_Position; float3 World : WORLD; };

// two triangles over the body's box, drawn with no corners given
WaterSeen WaterVertex(uint corner : SV_VertexID)
{
    float2 side = float2(corner == 1 || corner == 4 || corner == 5, corner == 2 || corner == 3 || corner == 5);
    float2 at = lerp(Box.xy, Box.zw, side) * TilesPerPixel;
    WaterSeen o;
    o.World = Corner.xyz + float3(at.x, -at.y / Flat, SurfaceLevel * Corner.w);
    o.At = mul(float4(o.World, 1), View);
    return o;
}

float2 InWater(float3 world) { return float2(world.x - Corner.x, (Corner.y - world.y) * Flat) / TilesPerPixel; }

float4 WaterPixel(WaterSeen i) : SV_Target
{
    SpotOnScreen = i.At.xy;
    SpotInWorld = i.World;
    SpotInWater = InWater(i.World);
    return float4(Look().rgb, 1);
}

// what the water has left and is still wet, in the whole picture
float4 WetPixel(float4 at : SV_Position) : SV_Target
{
    SpotOnScreen = at.xy;
    SpotInWorld = Hit(at.xy);
    SpotInWater = InWater(SpotInWorld);
    clip(float4(SpotInWater - Box.xy, Box.zw - SpotInWater));
    // a little under the surface as well: a pixel on the waterline is only partly covered by the water drawn after this
    clip(LevelOf(SpotInWorld) - SurfaceLevel + 0.02);
    return float4(Look().rgb, 1);
}
