// What every shader of a 3D scene shares: the camera, the sun and its shadows. b0 is left to the land's own numbers.

cbuffer Frame : register(b1)
{
    row_major float4x4 View;        // the world to the screen
    row_major float4x4 SunView;     // the world to the sun's picture
    float4 ToSun;                   // w: how much of it there is, 0 to 1
    float4 ToEye;                   // w: how much of the small distances below it takes, for how deep the sun's picture is
    float4 Screen;                  // its size in pixels, how wide the outlines are in pixels, how bumpy everything is
    float4 InShade;                 // what level ground is multiplied with in a shadow. w: one over the sun's picture's size
};

Texture2D<float> SunDepth : register(t8);
SamplerComparisonState SunSampler : register(s8);

// how much of the sun a spot gets
float Lit(float3 world, float bias)
{
    float4 at = mul(float4(world, 1), SunView);
    float2 uv = float2(at.x * 0.5 + 0.5, 0.5 - at.y * 0.5);
    if (any(abs(uv - 0.5) > 0.5)) return 1;     // the sun's picture ends somewhere

    float sum = 0;
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++)
        sum += SunDepth.SampleCmpLevelZero(SunSampler, uv + float2(x, y) * InShade.w, at.z - bias * ToEye.w);
    return lerp(1, sum / 9, ToSun.w);
}

// a colour with its hue moved, and its saturation and brightness multiplied
float3 Hsv(float3 c, float hue, float saturation, float value)
{
    float4 k = float4(0, -1.0 / 3, 2.0 / 3, -1);
    float4 p = c.g < c.b ? float4(c.bg, k.wz) : float4(c.gb, k.xy);
    float4 q = c.r < p.x ? float4(p.xyw, c.r) : float4(c.r, p.yzx);
    float d = q.x - min(q.w, q.y);
    float3 h = float3(abs(q.z + (q.w - q.y) / (6 * d + 1e-10)), d / (q.x + 1e-10), q.x);
    h = float3(frac(h.x + hue + 1), saturate(h.y * saturation), h.z * value);
    return h.z * lerp(1, saturate(abs(frac(h.xxx + float3(1, 2.0 / 3, 1.0 / 3)) * 6 - 3) - 1), h.y);
}
