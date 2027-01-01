// The lights of a 3D scene and how much of each gets to a spot. The numbers are the 2D light's (PointLight.hlsl), so a light
// means the same here.

// each light's surroundings as it sees them. The first ones have everything in them, the others only what stands still
TextureCubeArray<float> Shadows : register(t2);
TextureCubeArray<float> StillShadows : register(t3);
SamplerComparisonState ShadowSampler : register(s8);

static const int FirstStill = 8;

struct Light
{
    float4 At;              // w: its reach
    float4 Colour;          // times its brightness. w: how much of its reach is its soft edge
    float4 Cone;            // which way it shines on the ground, the cosine of half its width, and how much facing it matters
    float4 More;            // how soft the turn from it is, its cube of shadows or -1, and that one's near and far end
};

cbuffer Lights : register(b2)
{
    row_major float4x4 LightBack;
    float4 LightEye;
    float4 Ambient;         // w: how many lights there are
    float4 LightScreen;     // z: how much of each light is added on top
    Light All[64];
};

static const float ConeSoftness = 0.08;

float Compared(float4 at, float depth)
{
    [branch] if (at.w < FirstStill) return Shadows.SampleCmpLevelZero(ShadowSampler, at, depth);
    return StillShadows.SampleCmpLevelZero(ShadowSampler, float4(at.xyz, at.w - FirstStill), depth);
}

// how much of a light gets to a spot past what stands between them
float Reached(Light light, float3 world, float3 normal, const uint taps)
{
    float3 way = world + normal * 0.06 - light.At.xyz;
    float3 side = normalize(cross(way, abs(way.z) < 0.9 * length(way) ? float3(0, 0, 1) : float3(1, 0, 0))), up = normalize(cross(way, side));
    float wide = 0.03 * length(way);
    float sum = 0;
    [unroll] for (uint i = 0; i < taps; i++)
    {
        float around = i * 2.39996, from = sqrt((i + 0.5) / taps) * wide;
        float3 to = way + (side * cos(around) + up * sin(around)) * from;
        float far = max(abs(to.x), max(abs(to.y), abs(to.z))) * 0.985 - 0.02;
        sum += Compared(float4(to, light.More.y), light.More.w / (light.More.w - light.More.z) * (1 - light.More.z / max(far, light.More.z)));
    }

    return sum / taps;
}

// what a spot's colour is multiplied with, and what's added to it. Without a normal (0) it's in the air and faces them all
void LightUp(float3 world, float3 normal, const uint taps, out float3 times, out float3 added)
{
    times = Ambient.rgb;
    added = 0;
    [loop] for (int i = 0; i < (int) Ambient.w; i++)
    {
        Light light = All[i];
        float3 apart = world - light.At.xyz;
        float distance = length(apart), t = distance / light.At.w;
        if (t >= 1) continue;

        // brightest at the light, falling off to nothing at the edge of its reach
        float amount = (1 - smoothstep(1 - max(light.Colour.w, 0.01), 1, t)) * (1 - 0.35 * t);

        // facing it never adds light, turned away from it there's less
        float facing = distance > 0.01 ? dot(normal, -apart / distance) : 1;
        amount *= 1 - saturate(-facing / max(1 - light.More.x, 0.05)) * light.Cone.w;
        if (light.Cone.z > -1.5)
        {
            float flat = length(apart.xy);
            amount *= smoothstep(light.Cone.z - ConeSoftness, light.Cone.z + ConeSoftness, flat > 0.01 ? dot(apart.xy / flat, light.Cone.xy) : 1);
        }

        [branch] if (light.More.y >= 0 && amount > 0 && distance > light.More.z) amount *= Reached(light, world, normal, taps);
        times += min(light.Colour.rgb * amount, 1);
        added += min(light.Colour.rgb * amount * LightScreen.z, 1);
    }

    times = min(times, 1);
}
