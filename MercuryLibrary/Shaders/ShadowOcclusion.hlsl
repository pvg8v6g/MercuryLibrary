// ShadowOcclusion: hides a CharacterShadow wherever the map art stands in front of it, behind
// MercuryLibrary.ImageComponents.SceneDepth. Compile it with build_shaders.bat, which writes ShadowOcclusion.bin next to
// it (the library embeds the .bin, not this file).
//
// A character is one upright thing at one ground row, but a shadow lies flat on the ground, so each of its pixels
// stands on the ground at its own row: further down the screen is nearer the camera. A pixel of the shadow is
// shown when the art there is no nearer the camera than the character's feet (behind them, as for the character), or
// no nearer than the shadow's own spot on the ground at the character's height (the ground it lies on). Where the art
// is nearer than both (a rock rising in front of it), it's hidden.
//
// Input 0 is the shadow, ready to draw. Input 1 is the ground rows of the scene under it, lined up with it: red is the
// map row the ground under each pixel of the art stands at.

#define D2D_INPUT_COUNT 2
#define D2D_INPUT0_SIMPLE
#define D2D_INPUT1_SIMPLE
#define D2D_REQUIRES_SCENE_POSITION
#include "d2d1effecthelpers.hlsli"

// the character's ground row (map pixels)
float GroundRow;

// where the feet are in the shadow's picture (its own pixels down from its top)
float FeetY;

// map rows to one pixel of the picture (1 / the scale it is drawn at)
float RowsPerPixel;

D2D_PS_ENTRY(main)
{
    float4 c = D2DGetInput(0);
    float art = D2DGetInput(1).r;
    float y = D2DGetScenePosition().y;
    float lying = GroundRow + ((y - FeetY) * RowsPerPixel);
    float shown = max(saturate(GroundRow + 1.0 - art), saturate(lying + 1.0 - art));
    return c * shown;
}
