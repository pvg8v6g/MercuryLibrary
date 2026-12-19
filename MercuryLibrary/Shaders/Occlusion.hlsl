// Occlusion: hides a picture wherever the map art in front of it stands nearer the camera, behind
// MercuryLibrary.ImageComponents.SceneDepth and PictureBox.GroundRow. Compile it with build_shaders.bat, which writes
// Occlusion.bin next to it (the library embeds the .bin, not this file).
//
// Input 0 is the picture, ready to draw. Input 1 is the ground rows of the scene under it, lined up with it: red is the
// map row the ground under each pixel of the art stands at. Where that is lower on the map (a bigger row) than the
// picture's own ground row, the art is nearer the camera and the picture is hidden there. Ties go to the picture, and
// the cut is softened across one row so it isn't jagged.

#define D2D_INPUT_COUNT 2
#define D2D_INPUT0_SIMPLE
#define D2D_INPUT1_SIMPLE
#include "d2d1effecthelpers.hlsli"

// the picture's own ground row (map pixels)
float GroundRow;

D2D_PS_ENTRY(main)
{
    float4 c = D2DGetInput(0);
    float art = D2DGetInput(1).r;
    float shown = saturate(GroundRow + 1.0 - art);
    return c * shown;
}
