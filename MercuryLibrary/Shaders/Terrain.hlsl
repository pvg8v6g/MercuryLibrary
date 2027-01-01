// The land of a TerrainView: a ground picture on it, rock on its steep faces, shaded by the way each slope faces.
// Built twice, once for each entry point (TerrainVertex.bin and TerrainPixel.bin).

cbuffer Constants : register(b0)
{
    row_major float4x4 ViewProjection;

    // copies of the picture to one unit across and down the land
    float2 PictureScale;

    // 0 draws the picture as it is, 1 shades it fully
    float Shading;

    // how far up the picture (in units down the land) a unit of height shows, 0 for a picture from straight above
    float Lift;

    // toward the sun
    float3 Sun;

    // 1 with a picture laid over the ground's own, which covers all the land once
    float Overlaid;
    float2 OverlayScale;

    // the brush's ring on the ground: where, how big (0 for none), and how much a step south is squashed on the map
    float2 BrushAt;
    float BrushRadius;
    float BrushStretch;

    // how many kinds of rock there are, 0 for no rock, and whether there are shares of them
    float RockKinds;
    float PatchSize;

    // the part of the picture the sharper one covers: its corner and one over its size, 0 for none
    float4 DetailArea;

    float2 RockOrigin;
    float PixelsPerMetre;
    float MetresPerHeight;
    float TextureSize;
    float PatchAmount;
    int Seed;

    // 0 looking straight on like the camera that drew the picture, which never sees behind anything
    float SeesBehind;

    // the colour what's under water is seen through, by its alpha
    float4 Water;
};

Texture2D Picture : register(t0);
SamplerState PictureSampler : register(s0);
Texture2D Overlay : register(t1);
SamplerState OverlaySampler : register(s1);
Texture2D Detail : register(t2);
Texture2D Cover : register(t3);
Texture2DArray Shares : register(t4);

// two for every kind of rock: its own texture and the one in patches over it
Texture2DArray Rocks : register(t5);
SamplerState RockSampler : register(s5);

struct Corner
{
    float4 Position : SV_POSITION;
    float3 Normal : NORMAL;
    float3 Place : TEXCOORD0;

    // where ground the picture's camera can't see takes its picture from (down the land), and how hidden it is
    float2 Borrowed : TEXCOORD1;
};

Corner vertex(float3 position : POSITION, float3 normal : NORMAL, float2 borrowed : BORROWED)
{
    Corner corner;
    corner.Position = mul(float4(position, 1), ViewProjection);
    corner.Normal = normal;
    corner.Place = position;
    corner.Borrowed = borrowed;
    return corner;
}

float Random(int layer, int2 at)
{
    uint h = ((uint) Seed * 0x9E3779B1u) ^ ((uint) layer * 0x85EBCA77u) ^ ((uint) at.x * 0xC2B2AE3Du) ^ ((uint) at.y * 0x27D4EB2Fu);
    h ^= h >> 15;
    h *= 0x2C1B3C6Du;
    h ^= h >> 12;
    h *= 0x297A2D39u;
    h ^= h >> 15;
    return (h >> 8) * (1.0 / 16777216.0);
}

float4 Weights(float t)
{
    float u = 1 - t;
    return float4(u * u * u, 3 * t * t * t - 6 * t * t + 4, 3 * u * u * u - 6 * u * u + 4, t * t * t) / 6;
}

// soft noise with a spread of about 1. Scale is the size of its shapes
float Soft(int layer, float2 at, float scale)
{
    at /= scale * 0.693;
    float2 cell = floor(at);
    float4 wx = Weights(at.x - cell.x);
    float4 wy = Weights(at.y - cell.y);
    float sum = 0;
    [loop] for (int j = 0; j < 4; j++)
    {
        [loop] for (int i = 0; i < 4; i++)
        {
            int2 spot = (int2) cell + int2(i - 1, j - 1);
            float bell = (Random(layer, spot) + Random(layer + 7919, spot) + Random(layer + 15838, spot) - 1.5) * 2;
            sum += bell * wx[i] * wy[j];
        }
    }

    return sum / 0.4794;
}

float Layered(int layer, float2 at, float scale)
{
    float sum = 0, total = 0, strength = 1;
    [loop] for (int o = 0; o < 4; o++)
    {
        sum += Soft(layer + o * 31, at, scale) * strength;
        total += strength;
        strength *= 0.5;
        scale *= 0.5;
    }

    return sum / total;
}

float Brightness(float3 colour)
{
    return dot(colour, float3(0.2126, 0.7152, 0.0722));
}

// a rock's colour, and how its brightness changes across and down it, which is where its cracks are
void Look(float kind, float2 uv, float2 dx, float2 dy, float patch, out float3 colour, out float2 slope)
{
    const float Step = 1 / 256.0;
    float slice = kind * 2;
    colour = Rocks.SampleGrad(RockSampler, float3(uv, slice), dx, dy).rgb;
    slope.x = Brightness(Rocks.SampleGrad(RockSampler, float3(uv + float2(Step, 0), slice), dx, dy).rgb) - Brightness(Rocks.SampleGrad(RockSampler, float3(uv - float2(Step, 0), slice), dx, dy).rgb);
    slope.y = Brightness(Rocks.SampleGrad(RockSampler, float3(uv + float2(0, Step), slice), dx, dy).rgb) - Brightness(Rocks.SampleGrad(RockSampler, float3(uv - float2(0, Step), slice), dx, dy).rgb);
    slope /= 2 * Step;
    colour = lerp(colour, Rocks.SampleGrad(RockSampler, float3(uv, slice + 1), dx, dy).rgb, patch);
}

// how bright rock is by how much it faces the sun (0 away, 1 straight at it)
float Tone(float facing)
{
    if (facing < 0.35) return 0.22 + 0.14 * (facing / 0.35);
    if (facing < 0.55) return 0.36 + 0.49 * ((facing - 0.35) / 0.2);
    return min(1.15, 0.85 + 0.30 * ((facing - 0.55) / 0.25));
}

float3 ToScreen(float3 light)
{
    light = saturate(light);
    return light <= 0.0031308 ? light * 12.92 : 1.055 * pow(max(light, 0.0001), 1 / 2.4) - 0.055;
}

// which way the rock is turned for its texture, for a 3D scene to say otherwise
#ifndef ROCK_TURN
#define ROCK_TURN(n) (n)
#endif

// the rock at a spot. The texture is seen from the front or from the side, whichever way the rock faces, never from above:
// slabs stay upright
float3 Rock(float3 place, float3 n, float dark)
{
    // east, north and up, in metres
    float2 world = float2(place.x + RockOrigin.x, -(place.z * BrushStretch + RockOrigin.y)) / PixelsPerMetre;
    float height = place.y * MetresPerHeight;
    float3 turn = ROCK_TURN(n);
    float side = saturate((abs(turn.x) / (abs(turn.x) + abs(turn.y) + 0.0001) - 0.4) / 0.2);
    float2 front = float2(world.x, -height) / TextureSize;
    float2 turned = float2(world.y, -height) / TextureSize;
    float2 frontDx = ddx(front), frontDy = ddy(front), turnedDx = ddx(turned), turnedDy = ddy(turned);
    float2 sharesAt = place.xz * OverlayScale;
    float2 sharesDx = ddx(sharesAt), sharesDy = ddy(sharesAt);

    float patch = 0;
    if (PatchAmount > 0)
    {
        float spread = Layered(300, float2(world.x + world.y * 0.35, height - world.y * 0.8), PatchSize);
        patch = saturate((spread - (1.45 - PatchAmount * 3)) / 0.3);
    }

    float3 colour = 0;
    float2 frontSlope = 0, turnedSlope = 0;
    float total = 0;
    [loop] for (uint kind = 0; kind < (uint) RockKinds; kind++)
    {
        float amount = 1;
        if (RockKinds > 1) amount = Shares.SampleGrad(OverlaySampler, float3(sharesAt, kind / 4), sharesDx, sharesDy)[kind % 4];
        if (amount <= 0.002) continue;

        float3 one;
        float2 slope;
        [branch] if (side < 1)
        {
            Look(kind, front, frontDx, frontDy, patch, one, slope);
            colour += one * (1 - side) * amount;
            frontSlope += slope * amount;
        }

        [branch] if (side > 0)
        {
            Look(kind, turned, turnedDx, turnedDy, patch, one, slope);
            colour += one * side * amount;
            turnedSlope += slope * amount;
        }

        total += amount;
    }

    total = max(total, 0.0001);
    colour /= total;
    frontSlope /= total;
    turnedSlope /= total;

    // the cracks in the texture catch the light like real ones
    float3 crack = float3(frontSlope.x * (1 - side), turnedSlope.x * side * BrushStretch, -lerp(frontSlope.y, turnedSlope.y, side)) / TextureSize;
    float3 bent = normalize(n - 0.08 * (crack - dot(crack, n) * n));
    bent = normalize(lerp(n, bent, 0.55));

    // from the west, high up
    float light = Tone(dot(bent, float3(-0.5266, -0.1120, 0.8428)) * 0.5 + 0.5) * (1 - 0.5 * dark);
    colour *= light;
    float grey = (colour.r + colour.g + colour.b) / 3;
    return ToScreen(max(0, grey + (colour - grey) * 1.15));
}

float3 Ground(float2 at)
{
    float2 dx = ddx(at), dy = ddy(at);
#ifdef OWN_GROUND
    OWN_GROUND(at, dx, dy)
#endif
    float2 inside = (at - DetailArea.xy) * DetailArea.zw;
    float3 colour;
    [branch] if (DetailArea.z > 0 && all(inside > 0.001) && all(inside < 0.999))
        colour = Detail.SampleGrad(OverlaySampler, inside, dx * DetailArea.zw, dy * DetailArea.zw).rgb;
    else
        colour = Picture.SampleGrad(PictureSampler, at, dx, dy).rgb;
    return colour;
}

// how much rock shows on a face turned this way, for a 3D scene to say otherwise
#ifndef ROCK_SHOWS
#define ROCK_SHOWS(amount, normal) (amount)
#endif

float4 pixel(Corner corner) : SV_TARGET
{
    float3 normal = normalize(corner.Normal);

    // level ground comes out exactly as the picture was painted; slopes are lighter toward the sun and darker away
    const float Ambient = 0.45;
    float facing = saturate(dot(normal, Sun));
    float light = (Ambient + (1 - Ambient) * facing) / (Ambient + (1 - Ambient) * Sun.y);

    // where the camera that drew the picture sees this spot
    float3 color = Ground(float2(corner.Place.x, corner.Place.z - corner.Place.y * Lift) * PictureScale);
    if (Lift > 0)
    {
        // it sees slopes that face away from it too flat, so those take the ground from straight above
        if (RockKinds > 0)
        {
            float seen = dot(normal, float3(0, BrushStretch, sqrt(saturate(1 - BrushStretch * BrushStretch))));
            color = lerp(Ground(corner.Place.xz * PictureScale), color, smoothstep(0.12, 0.3, seen));
        }

        // and what's behind something higher not at all: its place shows what's in front of it
        color = lerp(color, Ground(float2(corner.Place.x, corner.Borrowed.x) * PictureScale), saturate(corner.Borrowed.y * 4) * SeesBehind);
    }

    if (RockKinds > 0)
    {
        color *= lerp(1, light, Shading);
        float3 cover = Cover.Sample(OverlaySampler, corner.Place.xz * OverlayScale).rgb;
        float amount = ROCK_SHOWS(max(saturate((cover.r - 0.35) / 0.15), saturate((0.72 - normal.y) / 0.1)), normal);
        color = lerp(color, Rock(corner.Place, float3(normal.x, -normal.z, normal.y), cover.g), amount);
        color = lerp(color, Water.rgb, Water.a * cover.b);
    }
    else
    {
        color *= lerp(1, light, Shading);
    }

    float4 over = Overlay.Sample(OverlaySampler, corner.Place.xz * OverlayScale);
    color = saturate(lerp(color, over.rgb, over.a * Overlaid));

    // the ring stays about 2 pixels thick however near it is
    float away = length((corner.Place.xz - BrushAt) * float2(1, BrushStretch));
    float ring = 1 - smoothstep(0.75, 1.75, abs(away - BrushRadius) / max(fwidth(away), 0.0001));
    color = lerp(color, float3(1, 0.95, 0.6), BrushRadius > 0 ? ring : 0);
    return float4(color, 1);
}
