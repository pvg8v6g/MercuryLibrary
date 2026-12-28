// The land of a TerrainView: a ground picture laid over it from straight above, shaded by the way each slope faces.
// Built twice, once for each entry point (TerrainVertex.bin and TerrainPixel.bin).

cbuffer Constants : register(b0)
{
    row_major float4x4 ViewProjection;

    // copies of the picture to one unit across and down the land
    float2 PictureScale;

    // 0 draws the picture as it is, 1 shades it fully
    float Shading;
    float Unused;

    // toward the sun
    float3 Sun;
    float Unused2;
};

Texture2D Picture : register(t0);
SamplerState PictureSampler : register(s0);

struct Corner
{
    float4 Position : SV_POSITION;
    float2 Uv : TEXCOORD0;
    float3 Normal : NORMAL;
};

Corner vertex(float3 position : POSITION, float3 normal : NORMAL)
{
    Corner corner;
    corner.Position = mul(float4(position, 1), ViewProjection);
    corner.Uv = position.xz * PictureScale;
    corner.Normal = normal;
    return corner;
}

float4 pixel(Corner corner) : SV_TARGET
{
    // level ground comes out exactly as the picture was painted; slopes are lighter toward the sun and darker away
    const float Ambient = 0.45;
    float facing = saturate(dot(normalize(corner.Normal), Sun));
    float light = (Ambient + (1 - Ambient) * facing) / (Ambient + (1 - Ambient) * Sun.y);
    float3 color = Picture.Sample(PictureSampler, corner.Uv).rgb;
    return float4(saturate(color * lerp(1, light, Shading)), 1);
}
