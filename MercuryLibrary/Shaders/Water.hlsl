// Water: the pixel shader behind MercuryLibrary.ImageComponents.Water. Compile it with build_shaders.bat, which writes
// Water.bin next to it (the library embeds the .bin, not this file).
//
// Input 0 is the scene drawn so far (the bed under the water, underwater props), sampled at an offset for the wobble.
// Input 1 is the water's field laid over the scene: red and green are the flow (0.5 is still), blue is the height of
// the bed. Input 2 is each pixel's water level (red) and wet line (green), from its body of water. Where the water level
// is above the bed there's water, as deep as the difference. Input 4 is the ground's own heights (optional), pixel for
// pixel: red the height, blue 1 where there is one, green the lowest level the water could be at and still touch the art
// there (see shoreHeight). Where there is a height it's the bed, so the water fills the real terrain with a sharp shore;
// elsewhere the field's bed is used. Input 5 is how wet what the water has left still is, red the ground and green props,
// and input 6 is where the scene is a prop (its alpha), which dries at its own speed.
//
// Besides the water itself it draws optional shoreline ripples: a web of light on the floor of the shallows along the
// shore, fading out into the water. They stay on the water.
//
// Splashes are rings spreading out from where something stepped or fell in: up to 8 at once, each (x, y) in map pixels,
// its age in seconds (below 0 or past its life it's off) and its size (0.3 a footstep, 1 something dropped in).
//
// The water of a 3D scene (SceneWater.hlsl) is this same look with its inputs read from the scene: it defines IN_SCENE and
// what the names below stand for.

#ifndef IN_SCENE
#define D2D_INPUT_COUNT 7
#define D2D_INPUT0_COMPLEX
#define D2D_INPUT1_COMPLEX
#define D2D_INPUT2_COMPLEX
#define D2D_INPUT3_COMPLEX
#define D2D_INPUT4_COMPLEX
#define D2D_INPUT5_COMPLEX
#define D2D_INPUT6_COMPLEX
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"

// the inputs at an offset in scene pixels
#define SEEN_AT(offset) D2DSampleInputAtOffset(0, offset)
#define FIELD_AT(offset) D2DSampleInputAtOffset(1, offset)
#define LEVELS D2DSampleInputAtOffset(2, float2(0, 0))
#define WAVES_AT(offset) D2DSampleInputAtOffset(3, offset)
#define GROUND D2DSampleInputAtOffset(4, float2(0, 0))
#define SHORE_AT(offset, own, level) shoreHeight(D2DSampleInputAtOffset(4, offset), own, level)
#define WETNESS D2DSampleInputAtOffset(5, float2(0, 0)).rg
#define PROP D2DSampleInputAtOffset(6, float2(0, 0)).a

// map pixels, so the pattern stays put in the world and scales with the map
#define PLACE ((D2DGetScenePosition().xy - Origin) / PixelScale)
#endif

#include "WaterBed.hlsli"

// the clock, and how input 2's red (the water's surface) and green (the line the ground is still wet up to) turn back
// into heights. Every body of water has its own level, so they're read per pixel
float Time;
float LevelMin;
float LevelRange;

// how the field's numbers turn back into heights and speeds
float BedMin;
float BedRange;
float MaxFlow;

// whether there are ground heights (input 4), and how its red turns back into heights
float HasHeights;
float HeightMin;
float HeightRange;

// where the field's top left corner is on the scene and how many scene pixels one map pixel is
float2 Origin;
float PixelScale;

// the look (see WaterStyle)
float DeepDepth;
float3 Tint;
float ShoreBrightness;
float ShoreReach;
float3 Pivot;
float BandStart;
float BandEnd;
float BandContrast;
float3 BandTint;
float DeepStart;
float DeepEnd;
float3 DeepColor;
float Murk;
float3 SurfaceColor;
float3 GlintColor;
float GlintSize;
float GlintStretch;
float3 RippleColor;
float RippleStrength;
float WaveSize;
float Wobble;
float ShallowWidth;
float RapidsSpeed;
float3 RoughColor;
float RoughStrength;
float WetDarkness;
float EdgeSoftness;

// the splashes (x, y, age, size)
float4 Splash0;
float4 Splash1;
float4 Splash2;
float4 Splash3;
float4 Splash4;
float4 Splash5;
float4 Splash6;
float4 Splash7;

// bodies standing or moving in the water: the middle of the ring the water makes around each and its two radii (zero is
// an empty slot), and which way it's moving (map pixels a second)
float4 Contact0;
float4 Contact1;
float4 Contact2;
float4 Contact3;
float4 ContactMove0;
float4 ContactMove1;
float4 ContactMove2;
float4 ContactMove3;

// the real waves (input 3's red is 0.5 plus a sixteenth of the surface's height): on while they move, and how far apart
// their cells are on the scene
float WaveOn;
float WaveCell;

float hash(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// smooth value noise, 0 to 1
float noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = hash(i);
    float b = hash(i + float2(1, 0));
    float c = hash(i + float2(0, 1));
    float d = hash(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// a neighbour's height (input 4), for measuring how near the shore is. Tall art covers the water a long way behind it, so
// the top of a spire is next to water it doesn't stand in: where the water passes behind the art instead of touching it
// (the level is under the neighbour's green), it's no shore and counts as the floor here
float shoreHeight(float4 neighbour, float own, float level)
{
    float above = HeightMin + neighbour.r * HeightRange - level;
    float behind = HeightMin + neighbour.g * HeightRange - level;
    return lerp(neighbour.r, own, step(0.0, above) * smoothstep(0.0, 0.03, behind));
}

// the surface's swell at p (map pixels), 0 to 1
float swell(float2 p)
{
    return noise(p / WaveSize) * 0.65 + noise(p / (WaveSize * 0.45) + 17.3) * 0.35;
}

// smooth noise with a spread of about -1 to 1 around 0, features about `size` map pixels
float field(float2 p, float size, float seed)
{
    return (noise(p / size + seed) - 0.5) * 5.0;
}

// two noise fields mixed round a circle as the clock turns, so it changes all the time and never drifts away
float turning(float2 p, float size, float seedA, float seedB, float c, float s)
{
    return field(p, size, seedA) * c + field(p, size, seedB) * s;
}

// the ripples of light on the floor of the shallows: the edges of slowly moving, warped cells, brightest where two cells
// meet, with a soft glow (the same recipe as the island's old Ripples frames)
float ripples(float2 p)
{
    float turn = Time * 6.2831853 / 5.0;
    float c = cos(turn);
    float s = sin(turn);
    float2 warp = float2(turning(p, 80.0, 11.1, 12.2, c, s), turning(p, 80.0, 13.3, 14.4, c, s)) * 7.0;
    float size = 34.0;
    float2 q = (p + warp) / size;
    float2 cell = floor(q);
    float2 f = frac(q);
    float f1 = 8.0;
    float f2 = 8.0;

    [unroll]
    for (int y = -1; y <= 1; y++)
    {
        [unroll]
        for (int x = -1; x <= 1; x++)
        {
            float2 g = float2(x, y);
            float2 id = cell + g;
            float phase = hash(id + 31.3) * 6.2831853;
            float radius = (4.0 + 4.0 * hash(id + 45.5)) / size;
            float2 spot = g + float2(hash(id), hash(id + 17.17)) + radius * float2(cos(turn + phase), sin(turn + phase));
            float d = length(spot - f);
            if (d < f1)
            {
                f2 = f1;
                f1 = d;
            }
            else if (d < f2)
            {
                f2 = d;
            }
        }
    }

    float edge = (f2 - f1) * size;
    return pow(exp(-edge / 3.2) + exp(-edge / 10.0) * 0.3, 1.3);
}

// the rings of one splash: how they tilt the surface (x, y) and how they shade it (z: above 0 the side facing the light,
// below 0 the side turned away). They spread fast and slow down, a couple of crests behind the leading one, uneven and
// broken along their length, and fade as they go. They show by bending the floor and shading it, not as lines of light
float3 ring(float2 p, float4 s)
{
    float size = s.w;
    float life = 1.1 + 0.7 * size;
    float age = s.z;
    if (age < 0.0 || age > life || size <= 0.0) return float3(0, 0, 0);

    float2 dv = p - s.xy;
    float seed = hash(floor(s.xy));

    // the ring wanders in and out a little, and the crests come and go along it
    float r = length(dv) + (noise(p / 7.0 + seed * 50.0) - 0.5) * (2.0 + 2.0 * size);
    float reach = 18.0 + 46.0 * size;
    float front = 1.5 + reach * (1.0 - exp(-age * 2.4));
    float wavelength = 5.0 + 2.5 * size;
    float x = r - front;
    float spread = x < 0.0 ? wavelength * 1.3 : wavelength * 0.5;
    float envelope = exp(-(x * x) / (2.0 * spread * spread));
    float fade = 1.0 - age / life;
    fade *= fade;
    float broken = 0.35 + 0.65 * noise(p / 9.0 + seed * 90.0 + age * 0.7);
    float k = 6.2831853 / wavelength;
    float strength = (0.8 + 0.5 * size) * fade * envelope * broken;

    float2 dir = dv / max(length(dv), 0.001);
    float tilt = cos(k * x) * strength;

    float3 result;
    result.xy = dir * tilt;
    result.z = dot(dir, float2(-0.6, -0.8)) * tilt * -1.0;

    // something dropped in churns the water briefly where it went in, broken up rather than a clean circle
    float crown = saturate(size - 0.6) * exp(-age * 6.0);
    float crownRadius = 2.0 + 3.0 * size + 22.0 * age;
    float churn = noise(p / 3.0 + seed * 20.0 + age * 4.0);
    result.z += crown * exp(-pow((r - crownRadius) / (2.0 + 2.0 * size), 2.0)) * smoothstep(0.35, 0.8, churn);
    return result;
}

// a body in the water. The surface rises against it in a thin rim of light hugging the body, and small rings leave
// it: a few gentle ones while it stands, stronger and more often while it moves, each left behind where it started so
// they trail like a wake. They stay close to the body rather than spreading across the water
float3 contact(float2 p, float4 c, float4 move)
{
    float3 result = float3(0, 0, 0);
    if (c.z <= 0.0) return result;

    float2 radii = c.zw;
    float squash = radii.y / radii.x;
    float speed = length(move.xy);
    float moving = saturate(speed / 35.0);

    // the rim, just outside the ring around the body, wavering a little
    float2 q = (p - c.xy) / radii;
    float e = length(q);
    float outside = (e - 1.0 - (noise(p / 3.0 + Time * 1.7) - 0.5) * 0.18) * radii.x;
    float rim = exp(-(outside * outside) / 2.2) * (outside > -1.5 ? 1.0 : 0.0);
    float2 away = q / max(e, 0.001);
    result.xy += away * rim * 0.6;
    result.z += rim * (0.75 + 0.25 * moving);

    // the rings, three at a time, a cycle apart
    float period = lerp(1.5, 0.7, moving);
    [unroll]
    for (int k = 0; k < 3; k++)
    {
        float age = frac(Time / period + k / 3.0) * period;
        float2 centre = c.xy - move.xy * age;
        float2 dv = (p - centre) / float2(1.0, squash);
        float r = length(dv) + (noise(p / 6.0 + k * 13.1) - 0.5) * 2.0;
        float front = radii.x + 2.0 + age * lerp(13.0, 22.0, moving);
        float x = r - front;
        float envelope = exp(-(x * x) / 8.0);
        float fade = 1.0 - age / period;
        fade *= fade;
        float broken = 0.4 + 0.6 * noise(p / 7.0 + k * 31.7 + age);
        float tilt = cos(x * 6.2831853 / 5.0) * (0.3 + 0.6 * moving) * fade * envelope * broken;
        float2 dir = dv / max(length(dv), 0.001);
        result.xy += dir * tilt;
        result.z += dot(dir, float2(-0.6, -0.8)) * tilt * -1.0;
    }

    return result;
}

struct Surface
{
    float2 slope;
    float glint;
    float boil;
};

// one copy of the moving surface. Glints lie across the screen like sunlight on the old water frames, whichever way the
// water runs
Surface layer(float2 p)
{
    Surface s;

    // which way the swell tilts, about -1 to 1
    float h = swell(p);
    float e = 1.5;
    s.slope = clamp(float2(swell(p + float2(e, 0)) - h, swell(p + float2(0, e)) - h) / e * WaveSize, -1.5, 1.5);

    // short streaks of light
    float g = noise(float2(p.x / (GlintSize * GlintStretch), p.y / GlintSize)) *
              noise(float2(p.x / (GlintSize * GlintStretch * 0.7), p.y / (GlintSize * 0.8)) + 41.7);
    s.glint = smoothstep(0.56, 0.86, g);

    // lumps of churned water, carried downstream with the swell (round, never streaks)
    s.boil = noise(p / 5.0 + 11.3) * 0.6 + noise(p / 11.0 + 4.1) * 0.4;
    return s;
}

D2D_PS_ENTRY(main)
{
    float4 here = SEEN_AT(float2(0, 0));
    float4 field = FIELD_AT(float2(0, 0));
    float4 levels = LEVELS;
    float bed = BedMin + field.b * BedRange;
    // the ground's own height, where there's one all round (blue is softened at the edge of what has heights)
    float4 ground = GROUND;
    bool real = HasHeights > 0.0 && ground.b > 0.99;
    if (real)
    {
        bed = HeightMin + ground.r * HeightRange;
    }
    float depth = LevelMin + levels.r * LevelRange - bed;

    float2 p = PLACE;

    // what the water has just left keeps its underwater colours, darkened, and gets its own back as it dries. Only up to
    // the line it's wet to, and only when that's over the surface, so still water has no wet edge
    float2 wetness = WETNESS;
    float prop = PROP;
    float wet = lerp(wetness.r, wetness.g, prop) * saturate((levels.g - levels.r) * LevelRange / 0.04) *
                saturate((LevelMin + levels.g * LevelRange - bed) / 0.04);
    float3 bare = lerp(here.rgb, bedLook(here.rgb) * (1.0 - WetDarkness), wet);
    if (depth <= 0.0) return float4(bare, here.a);

    // the flow: rivers carry the pattern downstream, still water drifts a little so it never freezes
    float2 flow = (field.rg * 2.0 - 1.0) * MaxFlow;
    float speed = length(flow);
    float2 drift = flow + float2(5.0, 1.5) * saturate(1.0 - speed / 10.0);

    // two copies a half cycle apart, each restarting while the other is showing, so the flow never smears
    float cycle = 1.0;
    float t0 = frac(Time / cycle);
    float t1 = frac(Time / cycle + 0.5);
    Surface a = layer(p - drift * t0 * cycle + floor(Time / cycle) * float2(37.1, 17.9));
    Surface b = layer(p - drift * t1 * cycle + floor(Time / cycle + 0.5) * float2(23.7, 51.3) + 300.0);
    float w = abs(1.0 - 2.0 * t0);
    float2 slope = lerp(a.slope, b.slope, w);
    float glint = lerp(a.glint, b.glint, w);
    float boil = lerp(a.boil, b.boil, w);

    // fast water is choppy: a steeper swell that bends the floor more (no white water)
    float rapids = smoothstep(RapidsSpeed * 0.6, RapidsSpeed * 1.5, speed);
    slope *= 1.0 + 1.5 * rapids;

    // splashes: their rings tilt the surface like the swell does, so they bend the floor and catch the light
    float3 rings = ring(p, Splash0) + ring(p, Splash1) + ring(p, Splash2) + ring(p, Splash3) +
                   ring(p, Splash4) + ring(p, Splash5) + ring(p, Splash6) + ring(p, Splash7);
    rings += contact(p, Contact0, ContactMove0) + contact(p, Contact1, ContactMove1) +
             contact(p, Contact2, ContactMove2) + contact(p, Contact3, ContactMove3);
    float aerate = 0.0;

    // rapids (input 2's blue): standing waves that stay put over the rocks while the water runs through them (they only
    // bend the floor and catch the light, never pale stripes), and lumps of churned water carried downstream
    float rough = levels.b;
    if (rough > 0.001)
    {
        float2 along = speed > 0.5 ? flow / speed : float2(0, 1);
        float2 across = float2(-along.y, along.x);
        float u = dot(p, along);
        float v = dot(p, across);
        // the crests bend and wander, and they're broken into short humps rather than rows across the river
        float phase = u * 6.2831853 / 11.0 + noise(float2(v / 16.0, 3.3)) * 7.0 + noise(float2(u / 30.0, v / 10.0) + 8.2) * 3.5 +
                      sin(Time * 2.6 + v * 0.21) * 0.5;
        float humps = smoothstep(0.4, 0.75, noise(float2(u / 15.0, v / 8.0) + 21.7));
        float height = (0.35 + 0.65 * noise(p / 14.0 + Time * 0.35)) * humps * rough;
        slope += along * cos(phase) * height * 1.4;
        float churn = smoothstep(0.42, 0.8, boil) * (0.55 + 0.45 * noise(p / 6.0 + Time * 1.8));
        aerate += churn * 0.8 * rough;
    }
    // the real waves (a waterfall pouring in, things dropped in): the surface's own slope bends the floor and shades it,
    // like the swell does
    if (WaveOn > 0.0)
    {
        float hl = WAVES_AT(float2(-WaveCell, 0)).r;
        float hr = WAVES_AT(float2(WaveCell, 0)).r;
        float hu = WAVES_AT(float2(0, -WaveCell)).r;
        float hd = WAVES_AT(float2(0, WaveCell)).r;
        // height per map pixel (the picture holds a sixteenth of the height, measured two cells apart)
        float2 grad = float2(hr - hl, hd - hu) * 16.0 / 4.0;
        slope += grad * 8.4;
        rings.z += dot(grad, float2(0.6, 0.8)) * 3.6;

        // a hollow in the water looks darker (you're looking down into it) and raised water lighter
        float lift = (WAVES_AT(float2(0, 0)).r - 0.5) * 16.0;
        rings.z += clamp(lift * 0.09, -0.55, 0.3);
    }

    slope = clamp(slope + rings.xy * 1.8, -2.5, 2.5);

    float cover = smoothstep(0.0, EdgeSoftness, depth);
    float d = depth / max(DeepDepth, 0.001);

    // how far this pixel is from the waterline, in map pixels: the depth over how fast the floor rises, measured across
    // 16 map pixels so it's smooth (where the floor is flat it's far from any shore)
    float reach = 8.0 * PixelScale;
    float rx = FIELD_AT(float2(reach, 0)).b - FIELD_AT(float2(-reach, 0)).b;
    float ry = FIELD_AT(float2(0, reach)).b - FIELD_AT(float2(0, -reach)).b;
    float rise = length(float2(rx, ry)) * BedRange / 16.0;
    if (real)
    {
        float level = LevelMin + levels.r * LevelRange;
        rx = SHORE_AT(float2(reach, 0), ground.r, level) -
             SHORE_AT(float2(-reach, 0), ground.r, level);
        ry = SHORE_AT(float2(0, reach), ground.r, level) -
             SHORE_AT(float2(0, -reach), ground.r, level);
        rise = length(float2(rx, ry)) * HeightRange / 16.0;
    }
    float fromShore = depth / max(rise, 0.0001);

    // the shoreline ripples hug the shore: about ShallowWidth map pixels out from the waterline, wandering wider and
    // narrower along the bank so they never make a straight band (the shallows' brightening isn't limited by this)
    float width = ShallowWidth * (0.55 + 0.9 * noise(p / 45.0 + 3.7));
    // the ripples on the floor fade out a little past that, so their edge breaks up into the water
    float rippleReach = 1.0 - smoothstep(0.0, width * 2.2, fromShore);

    // looking through the water: the bed bends with the swell, a little more where it's deeper
    float2 bend = slope * Wobble * PixelScale * (0.4 + 0.6 * saturate(d)) * cover;
    float3 col = bedLook(SEEN_AT(bend).rgb);

    // the floor: tinted, brighter in the clear shallows, then a band with more contrast before the drop
    float band = smoothstep(BandStart, BandEnd, d);
    col = Pivot + (col - Pivot) * (1.0 + BandContrast * band);
    // the brightening fades out around half of ShoreReach, feathered across twice ShoreReach so its edge is soft
    float bright = 1.0 + (ShoreBrightness - 1.0) * (1.0 - smoothstep(-0.5 * ShoreReach, 1.5 * ShoreReach, d));
    col = max(col, 0.0) * Tint * bright * lerp(float3(1, 1, 1), BandTint, band);

    // then it falls away into the deep
    float deep = smoothstep(DeepStart, DeepEnd, d);
    col = lerp(col, DeepColor, saturate(Murk + (1.0 - Murk) * deep));

    // churned water is full of air: paler and harder to see through
    col = lerp(col, RoughColor, saturate(aerate * RoughStrength));

    // shoreline ripples: light on the floor of the shallows, bent with the floor, fading out into the water
    if (RippleStrength > 0.0)
    {
        float shallows = (1.0 - smoothstep(0.35, 0.8, d)) * rippleReach;
        col += RippleColor * ripples(p + bend / PixelScale) * shallows * RippleStrength;
    }

    // the surface's own light, laid on like the old Linear Dodge frames
    float sheen = saturate(dot(slope, float2(-0.6, -0.8)));
    col += SurfaceColor + GlintColor * saturate(glint + sheen * 0.15);
    // splash rings: the floor under them lighter and darker as they tilt, and the side facing the sky catching its colour
    float shade = clamp(rings.z, -1.0, 1.0);
    col *= 1.0 + shade * 0.5;
    col += GlintColor * 0.75 * clamp(shade, -0.3, 1.0);

    return float4(lerp(bare, col, cover), here.a);
}
