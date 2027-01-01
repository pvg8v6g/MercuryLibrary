// Night and lamps in a 3D scene, over the finished picture: everything is multiplied by the darkness, which every light
// pushes back as far as it reaches, and a little of each light is added on top. Where a pixel holds something near and
// something far each of its samples is worked out by itself, so there's no seam around anybody.

#include "SceneLights.hlsli"

Texture2DMS<float> Depth : register(t0);

float3 InWorld(float2 at, float depth)
{
    float4 world = mul(float4(at.x / LightScreen.x * 2 - 1, 1 - at.y / LightScreen.y * 2, depth, 1), LightBack);
    return world.xyz / world.w;
}

float3 SpotAt(int2 at, int which) { return InWorld(at + 0.5, Depth.Load(clamp(at, 0, (int2) LightScreen.xy - 1), which)); }

// from a spot to the nearer of its two neighbours, which is more likely on the same thing
float3 Across(int2 at, int2 step, int which, float3 here)
{
    float3 before = here - SpotAt(at - step, which), after = SpotAt(at + step, which) - here;
    return abs(dot(before, LightEye.xyz)) < abs(dot(after, LightEye.xyz)) ? before : after;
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
    if (dot(normal, LightEye.xyz) < 0) normal = -normal;
    LightUp(world, normal, 16, o.Times.rgb, o.Added.rgb);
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
