// What a 3D scene draws over the whole picture at once.

Texture2DMS<float> Depth : register(t0);

// one triangle that covers the picture, drawn with no corners given
float4 CoverVertex(uint corner : SV_VertexID) : SV_Position { return float4(corner == 1 ? 3 : -1, corner == 2 ? 3 : -1, 0, 1); }

// the depth as one number a pixel: the farthest, so what stands behind somebody's edge isn't taken for touching them
float DepthPixel(float4 at : SV_Position) : SV_Target
{
    uint width, height, samples;
    Depth.GetDimensions(width, height, samples);
    float far = 0;
    for (uint i = 0; i < samples; i++) far = max(far, Depth.Load((int2) at.xy, i));
    return far;
}
