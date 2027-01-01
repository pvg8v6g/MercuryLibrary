// Flat pictures in a 3D scene that are always turned to the camera, the drops of a splash, and what lies over all of it.

Texture2D<float4> Picture : register(t0);
Texture2D<float> Far : register(t1);
SamplerState Smooth : register(s0);

struct Card
{
    float4 At;              // its middle. w: how many tiles before something it starts to fade, 0 for not at all
    float4 Across;          // from the middle to its right side. w: 1 for a round dot of its own colour
    float4 Up;              // and to its top
    float4 Colour;
    float4 Part;            // of the picture: its left, top, right and bottom side
};

cbuffer Cards : register(b1)
{
    row_major float4x4 View;
    row_major float4x4 Back;
    float4 ToEye;           // w: how many tiles nearer they count as being
    float4 Screen;
    Card All[256];
};

struct CardSeen { float4 At : SV_Position; float2 Uv : TEXCOORD; float3 World : WORLD; nointerpolation uint Number : NUMBER; };

CardSeen CardVertex(uint corner : SV_VertexID, uint number : SV_InstanceID)
{
    Card card = All[number];
    float2 side = float2(corner == 1 || corner == 4 || corner == 5, corner == 2 || corner == 3 || corner == 5);
    CardSeen o;
    o.Uv = lerp(card.Part.xy, card.Part.zw, side);
    o.Number = number;
    o.World = card.At.xyz + card.Across.xyz * (side.x * 2 - 1) + card.Up.xyz * (1 - side.y * 2);
    o.At = mul(float4(o.World, 1), View);
    o.World += ToEye.xyz * ToEye.w;
    float4 near = mul(float4(o.World, 1), View);
    o.At.z = near.z / near.w * o.At.w;
    return o;
}

float4 CardPixel(CardSeen i) : SV_Target
{
    Card card = All[i.Number];
    if (card.Across.w > 0)
    {
        float from = length(i.Uv * 2 - 1);
        return card.Colour * (1 - smoothstep(1 - fwidth(from), 1, from));
    }

    float4 colour = Picture.Sample(Smooth, i.Uv) * card.Colour;
    if (card.At.w <= 0) return colour;

    float2 uv = i.At.xy / Screen.xy;
    float4 behind = mul(float4(uv.x * 2 - 1, 1 - uv.y * 2, Far.Load(int3(i.At.xy, 0)), 1), Back);
    return colour * saturate(dot(i.World - behind.xyz / behind.w, ToEye.xyz) / card.At.w);
}

// all over the picture, pixel for pixel
float4 OverPixel(float4 at : SV_Position) : SV_Target { return Picture.Load(int3(at.xy, 0)); }
