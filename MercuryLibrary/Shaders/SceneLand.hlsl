// The land of a 3D scene: what a TerrainView shows (Terrain.hlsl), standing in the world with the sun's shadows on it.
#include "SceneFrame.hlsli"

// of a cliff seen from behind there's only the lip, a pixel thin, which is ground and not a line of rock
#define ROCK_SHOWS(normal) smoothstep(-0.15, 0, dot(float3(normal.x, -normal.z, normal.y), ToEye.xyz))
#include "Terrain.hlsl"

cbuffer Laid : register(b4)
{
    float3 LaidAt;          // its north west corner
    float TilesPerPixel;    // the land is measured in map pixels
};

struct LandSeen { Corner Land; float3 World : WORLD; };

float3 InWorld(float3 position) { return LaidAt + float3(position.x, -position.z, position.y) * TilesPerPixel; }

LandSeen LandVertex(float3 position : POSITION, float3 normal : NORMAL, float2 borrowed : BORROWED)
{
    LandSeen o;
    o.World = InWorld(position);
    o.Land.Position = mul(float4(o.World, 1), View);
    o.Land.Normal = normal;
    o.Land.Place = position;
    o.Land.Borrowed = borrowed;
    return o;
}

float4 LandSunVertex(float3 position : POSITION) : SV_Position { return mul(float4(InWorld(position), 1), SunView); }

float4 LandPixel(LandSeen i) : SV_Target
{
    // its colours are worked out as they look on the screen, and the scene mixes them as light
    float3 colour = pixel(i.Land).rgb;
    colour = colour <= 0.04045 ? colour / 12.92 : pow(abs(colour + 0.055) / 1.055, 2.4);
    float3 normal = normalize(i.Land.Normal);
    return float4(colour * lerp(InShade.rgb, 1, Lit(i.World + float3(normal.x, -normal.z, normal.y) * 0.05 * saturate((1 - normal.y) * 4), 0.0003)), 1);
}
