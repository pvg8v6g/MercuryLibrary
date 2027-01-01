// Night and lamps in a 3D scene, over the finished picture: everything is multiplied by the darkness, which every light
// pushes back as far as it reaches, and a little of each light is added on top. The numbers are the 2D light's
// (PointLight.hlsl), so a light means the same here. Where a pixel holds something near and something far each of its
// samples is worked out by itself, so there's no seam around anybody.

Texture2DMS<float> Depth : register(t0);
TextureCubeArray<float> Shadows : register(t1);
SamplerComparisonState ShadowSampler : register(s8);

struct Light
{
    float4 At;              // w: its reach
    float4 Colour;          // times its brightness. w: how much of its reach is its soft edge
    float4 Cone;            // which way it shines on the ground, the cosine of half its width, and how much facing it matters
    float4 More;            // how soft the turn from it is, its cube of shadows or -1, and that one's near and far end
};

cbuffer Lights : register(b1)
{
    row_major float4x4 Back;
    float4 ToEye;
    float4 Ambient;         // w: how many lights there are
    float4 Screen;          // z: how much of each light is added on top. w: the size of a cube's side
    Light All[64];
};

static const float ConeSoftness = 0.08;

float3 InWorld(float2 at, float depth)
{
    float4 world = mul(float4(at.x / Screen.x * 2 - 1, 1 - at.y / Screen.y * 2, depth, 1), Back);
    return world.xyz / world.w;
}

float3 SpotAt(int2 at, int which) { return InWorld(at + 0.5, Depth.Load(clamp(at, 0, (int2) Screen.xy - 1), which)); }

// from a spot to the nearer of its two neighbours, which is more likely on the same thing
float3 Across(int2 at, int2 step, int which, float3 here)
{
    float3 before = here - SpotAt(at - step, which), after = SpotAt(at + step, which) - here;
    return abs(dot(before, ToEye.xyz)) < abs(dot(after, ToEye.xyz)) ? before : after;
}

// how much of a light gets to a spot past what stands between them
float Reached(Light light, float3 world, float3 normal)
{
    float3 way = world + normal * 0.06 - light.At.xyz;
    float3 side = normalize(cross(way, abs(way.z) < 0.9 * length(way) ? float3(0, 0, 1) : float3(1, 0, 0))), up = normalize(cross(way, side));
    float wide = 0.03 * length(way);
    float sum = 0;
    [unroll] for (int i = 0; i < 16; i++)
    {
        float around = i * 2.39996, from = sqrt((i + 0.5) / 16) * wide;
        float3 to = way + (side * cos(around) + up * sin(around)) * from;
        float far = max(abs(to.x), max(abs(to.y), abs(to.z))) * 0.985 - 0.02;
        sum += Shadows.SampleCmpLevelZero(ShadowSampler, float4(to, light.More.y), light.More.w / (light.More.w - light.More.z) * (1 - light.More.z / max(far, light.More.z)));
    }

    return sum / 16;
}

struct Lighted { float4 Added : SV_Target0; float4 Times : SV_Target1; };

Lighted LightAt(float2 at, int which)
{
    Lighted o;
    o.Added = 0;
    o.Times = float4(Ambient.rgb, 1);
    float depth = Depth.Load((int2) at, which);
    if (depth >= 1) return o;

    float3 world = InWorld(at, depth);
    float3 normal = normalize(cross(Across((int2) at, int2(1, 0), which, world), -Across((int2) at, int2(0, 1), which, world)));
    if (dot(normal, ToEye.xyz) < 0) normal = -normal;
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

        [branch] if (light.More.y >= 0 && amount > 0 && distance > light.More.z) amount *= Reached(light, world, normal);
        o.Times.rgb += min(light.Colour.rgb * amount, 1);
        o.Added.rgb += min(light.Colour.rgb * amount * Screen.z, 1);
    }

    o.Times.rgb = min(o.Times.rgb, 1);
    return o;
}

// the pixels that hold more than one thing
void EdgePixel(float4 at : SV_Position)
{
    uint width, height, samples;
    Depth.GetDimensions(width, height, samples);
    float near = 1, far = 0;
    for (uint i = 0; i < samples; i++)
    {
        float depth = Depth.Load((int2) at.xy, i);
        near = min(near, depth);
        far = max(far, depth);
    }

    clip(length(InWorld(at.xy, far) - InWorld(at.xy, near)) - 0.15);
}

Lighted LightPixel(float4 at : SV_Position) { return LightAt(at.xy, 0); }
Lighted LightSamplePixel(float4 at : SV_Position, uint which : SV_SampleIndex) { return LightAt(floor(at.xy) + 0.5, which); }
