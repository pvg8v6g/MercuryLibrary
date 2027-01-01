// The land of a 3D scene: what a TerrainView shows (Terrain.hlsl), standing in the world with the sun's shadows on it.
#include "SceneFrame.hlsli"

// of a cliff seen from behind there's only the lip, a pixel thin, which is ground and not a line of rock. In a fold between
// two steep faces the slope turns away as well, but the faces themselves don't, and that stays rock. The stones along a
// lip are all rock
static bool IsStone;
static float3 Face;         // which way the piece of land in this pixel itself lies
#define ROCK_SHOWS(amount, normal) IsStone ? 1 : (amount) * max(smoothstep(-0.15, 0, dot(float3(normal.x, -normal.z, normal.y), ToEye.xyz)), saturate((0.72 - Face.z) / 0.1))

// where the slope turns so sharply that it's smoothed into something the face isn't, the texture goes by the face, or it
// would be pulled long on it
#define ROCK_TURN(n) lerp(n, Face, saturate((1 - dot(n, Face)) * 4))

cbuffer Laid : register(b4)
{
    float3 LaidAt;          // its north west corner
    float TilesPerPixel;    // the land is measured in map pixels
    float2 TexturesAt;      // that corner from where the ground's textures start, in tiles
    float RepeatsPerTile;
    float TextureCount;     // 0 when it has a picture instead
};

// textures that repeat, and how much of each there is
Texture2DArray GroundTextures : register(t6);
Texture2DArray GroundShares : register(t7);
#define OWN_GROUND(at, dx, dy) [branch] if (TextureCount > 0) return Textured(at, dx, dy);
float3 Textured(float2 at, float2 dx, float2 dy);
#include "Terrain.hlsl"

float3 Textured(float2 at, float2 dx, float2 dy)
{
    float2 scale = TilesPerPixel / PictureScale * RepeatsPerTile;
    float2 spot = at * scale + TexturesAt * RepeatsPerTile;
    float3 colour = 0;
    float total = 0;
    [loop] for (uint kind = 0; kind < (uint) TextureCount; kind++)
    {
        float amount = TextureCount > 1 ? GroundShares.SampleGrad(OverlaySampler, float3(at, kind / 4), dx, dy)[kind % 4] : 1;
        if (amount <= 0.002) continue;

        colour += GroundTextures.SampleGrad(RockSampler, float3(spot, kind), dx * scale, dy * scale).rgb * amount;
        total += amount;
    }

    return colour / max(total, 0.0001);
}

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
    Face = normalize(cross(ddx(i.World), ddy(i.World)));
    if (Face.z < 0) Face = -Face;

    // a stone keeps how deep in the joint to the next one it is where the ground keeps what it borrows
    IsStone = i.Land.Borrowed.y > 1;
    float joint = IsStone ? i.Land.Borrowed.x : 0;
    if (IsStone) i.Land.Borrowed = 0;

    // its colours are worked out as they look on the screen, and the scene mixes them as light
    float3 colour = pixel(i.Land).rgb * (1 - 0.5 * joint);
    colour = colour <= 0.04045 ? colour / 12.92 : pow(abs(colour + 0.055) / 1.055, 2.4);
    float3 normal = normalize(i.Land.Normal);
    return float4(colour * lerp(InShade.rgb, 1, Lit(i.World + float3(normal.x, -normal.z, normal.y) * 0.05 * saturate((1 - normal.y) * 4), 0.0003)), 1);
}
