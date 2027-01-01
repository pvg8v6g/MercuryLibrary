// The models of a 3D scene: characters held by their bones (Body) and many copies of one prop (Prop). Three flat tones,
// a dark line around them, and a light one around whoever is hidden behind something.
#include "SceneFrame.hlsli"

cbuffer Body : register(b2) { row_major float4x4 Bones[256]; };

cbuffer Part : register(b3)
{
    float4 PartColour;
    float HoleAt;       // less of the picture than this is a hole, below 0 for none
    float Opacity;
    float Feet;         // how high up the ground under it is
    float PaintBlend;   // how the paint mixes: 0 flat, or one more than its place in BlendMode
    float4 Paint;       // a colour laid over it after the light, as it looks on the screen. a: how much of it
};

Texture2D Colours : register(t0);
Texture2D Bumps : register(t1);
SamplerState Smooth : register(s0);

struct ModelPoint { float3 At : POSITION; float3 Normal : NORMAL; float4 Tangent : TANGENT; float2 Uv : TEXCOORD; };
struct BodyPoint { ModelPoint Model; float4 Weights : WEIGHTS; uint4 Bone : BONES; };

// how far east, north and up every point of a copy gets, and what it's coloured with
struct PropPoint { ModelPoint Model; float4 East : EAST; float4 North : NORTH; float4 Up : UP; float4 Tint : TINT; };
struct Seen { float4 Place : SV_Position; float3 World : WORLD; float3 Normal : NORMAL; float4 Tangent : TANGENT; float2 Uv : TEXCOORD; float4 Tint : TINT; };

// which way a surface faces after a turn, a size and any stretch or lean
float3 Faced(float3 normal, float3x3 m)
{
    float3 a = cross(m[1], m[2]), b = cross(m[2], m[0]), c = cross(m[0], m[1]);
    return normalize((normal.x * a + normal.y * b + normal.z * c) * (dot(m[0], a) < 0 ? -1 : 1));
}

Seen Posed(BodyPoint p)
{
    float4x4 m = Bones[p.Bone.x] * p.Weights.x + Bones[p.Bone.y] * p.Weights.y + Bones[p.Bone.z] * p.Weights.z + Bones[p.Bone.w] * p.Weights.w;

    // a model without bones, or a point that hangs on none of them
    if (!any(p.Weights)) m = Bones[0];
    Seen o;
    o.World = mul(float4(p.Model.At, 1), m).xyz;
    o.Normal = Faced(p.Model.Normal, (float3x3) m);
    o.Tangent = float4(normalize(mul(p.Model.Tangent.xyz, (float3x3) m)), p.Model.Tangent.w);
    o.Uv = p.Model.Uv;
    o.Tint = 1;
    o.Place = mul(float4(o.World, 1), View);
    return o;
}

Seen Placed(PropPoint p)
{
    Seen o;
    float3x3 m = transpose(float3x3(p.East.xyz, p.North.xyz, p.Up.xyz));
    o.World = mul(p.Model.At, m) + float3(p.East.w, p.North.w, p.Up.w);
    o.Normal = Faced(p.Model.Normal, m);
    o.Tangent = float4(normalize(mul(p.Model.Tangent.xyz, m)), p.Model.Tangent.w);
    o.Uv = p.Model.Uv;
    o.Tint = p.Tint;
    o.Place = mul(float4(o.World, 1), View);
    return o;
}

// which way a surface faces on the screen
float2 Outward(float3 normal)
{
    float2 way = mul(float4(normal, 0), View).xy * Screen.xy;
    return way / max(length(way), 0.0001);
}

// the same model a little fatter and inside out, which leaves a line around everything that stands out. It's a little
// behind, so it only shows where something ends and not as specks on the cloth
Seen Lined(Seen o)
{
    o.Place = mul(float4(o.World - ToEye.xyz * 0.012, 1), View);
    o.Place.xy += Outward(o.Normal) * Screen.z * 2 / Screen.xy * o.Place.w;
    return o;
}

struct SunSeen { float4 Place : SV_Position; float2 Uv : TEXCOORD; };
SunSeen FromSun(Seen seen) { SunSeen o; o.Place = mul(float4(seen.World, 1), SunView); o.Uv = seen.Uv; return o; }

Seen BodyVertex(BodyPoint p) { return Posed(p); }
Seen BodyLineVertex(BodyPoint p) { return Lined(Posed(p)); }
SunSeen BodySunVertex(BodyPoint p) { return FromSun(Posed(p)); }
Seen PropVertex(PropPoint p) { return Placed(p); }
Seen PropLineVertex(PropPoint p) { return Lined(Placed(p)); }
SunSeen PropSunVertex(PropPoint p) { return FromSun(Placed(p)); }

// someone behind a tree, a house or a cliff: only the parts that are at least this far behind it, so that grass and
// floorboards at their feet don't count. The feet themselves need more: on a hill that rises towards us it's a long way
// through the ground to a toe that's only just in it
float Closer(float3 world)
{
    float4 at = mul(float4(world + ToEye.xyz * (0.3 + 0.9 * saturate(1 - (world.z - Feet) / 0.35)), 1), View);
    return at.z / at.w;
}
float4 BodyHiddenVertex(BodyPoint p) : SV_Position
{
    Seen seen = Posed(p);
    seen.Place.z = Closer(seen.World) * seen.Place.w;
    return seen.Place;
}

// the line around those, wider than the usual one and there even when that's off
float4 HiddenLine(BodyPoint p, float wide)
{
    Seen o = Posed(p);
    o.Place.z = Closer(o.World) * o.Place.w;
    o.Place.xy += Outward(o.Normal) * max(Screen.z * 1.4, 2) * wide * 2 / Screen.xy * o.Place.w;
    return o.Place;
}

float4 BodyHiddenLineVertex(BodyPoint p) : SV_Position { return HiddenLine(p, 1); }
float4 HiddenLinePixel() : SV_Target { return float4(1, 0.93, 0.74, 0.5); }

// and a dark one around that, for white walls
float4 BodyHiddenEdgeVertex(BodyPoint p) : SV_Position { return HiddenLine(p, 1.8); }
float4 HiddenEdgePixel() : SV_Target { return float4(0.02, 0.02, 0.03, 0.5); }

float3 Own(Seen i)
{
    float4 colour = Colours.Sample(Smooth, i.Uv);
    clip(colour.a - HoleAt);
    return colour.rgb * PartColour.rgb * i.Tint.rgb;
}

float Grey(float3 c) { return dot(c, float3(0.3, 0.59, 0.11)); }

// the paint over what's there, as a picture's tint is on a flat canvas
float3 Painted(float3 linearColour)
{
    if (Paint.a <= 0) return linearColour;

    float3 a = pow(saturate(linearColour), 1 / 2.2), b = Paint.rgb, o = b;
    int blend = (int) round(PaintBlend);
    if (blend == 1) o = a * b;
    else if (blend == 2) o = a + b - a * b;
    else if (blend == 3) o = min(a, b);
    else if (blend == 4) o = max(a, b);
    else if (blend == 6) o = 1 - min((1 - a) / max(b, 0.001), 1);
    else if (blend == 7) o = a + b - 1;
    else if (blend == 8) o = Grey(a) < Grey(b) ? a : b;
    else if (blend == 9) o = Grey(a) > Grey(b) ? a : b;
    else if (blend == 10) o = a / max(1 - b, 0.001);
    else if (blend == 11) o = a + b;
    else if (blend == 12) o = lerp(2 * a * b, 1 - 2 * (1 - a) * (1 - b), step(0.5, a));
    else if (blend == 13) o = lerp(a - (1 - 2 * b) * a * (1 - a), a + (2 * b - 1) * (sqrt(a) - a), step(0.5, b));
    else if (blend == 14) o = lerp(2 * a * b, 1 - 2 * (1 - a) * (1 - b), step(0.5, b));
    else if (blend == 15) o = lerp(1 - min((1 - a) / max(2 * b, 0.001), 1), a / max(2 - 2 * b, 0.001), step(0.5, b));
    else if (blend == 16) o = a + 2 * b - 1;
    else if (blend == 17) o = lerp(min(a, 2 * b), max(a, 2 * b - 1), step(0.5, b));
    else if (blend == 19) o = abs(a - b);
    else if (blend == 20) o = a + b - 2 * a * b;
    else if (blend == 21 || blend == 23) o = b + Grey(a) - Grey(b);
    else if (blend == 22) o = lerp(Grey(a), a, max(b.r, max(b.g, b.b)) - min(b.r, min(b.g, b.b)));
    else if (blend == 24) o = a + Grey(b) - Grey(a);
    else if (blend == 25) o = a - b;
    return pow(lerp(a, saturate(o), Paint.a), 2.2);
}

float4 ModelPixel(Seen i, bool isFront : SV_IsFrontFace) : SV_Target
{
    float3 colour = Own(i);
    float3 bump = Bumps.Sample(Smooth, i.Uv).xyz * 2 - 1;
    float3 face = normalize(i.Normal) * (isFront ? 1 : -1);
    float3 t = normalize(i.Tangent.xyz), b = cross(face, t) * i.Tangent.w;
    float3 n = normalize(t * bump.x * Screen.w + b * bump.y * Screen.w + face * max(bump.z, 0.2));

    // three flat tones: shadow, its own colour, and a little brighter
    float light = saturate(dot(n, ToSun.xyz)) * 0.955 * smoothstep(0.35, 0.65, Lit(i.World + face * 0.015, 0.0006));
    float soft = max(fwidth(light), 0.012);
    float3 shaded = Hsv(colour, -0.017, 1.38, 0.62), bright = Hsv(colour, 0.004, 0.95, 1.12);
    float3 o = lerp(shaded, colour, smoothstep(0.18 - soft, 0.18 + soft, light));
    return float4(Painted(lerp(o, bright, smoothstep(0.62 - soft, 0.62 + soft, light))), Opacity);
}

// a darker shade of what it goes around
float4 LinePixel(Seen i) : SV_Target { return float4(Painted(Hsv(Own(i), -0.02, 1.3, 0.16)), 1); }

// only for what has holes: anything else writes its depth without a pixel shader
void ModelSunPixel(SunSeen i) { clip(Colours.Sample(Smooth, i.Uv).a - HoleAt); }
