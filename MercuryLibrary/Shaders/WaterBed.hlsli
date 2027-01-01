// How water recolours what's under it (see WaterBed.cs), shared by the water and by pictures still wet from it.

float3 BedTone;
float BedHueStrength;
float BedSaturation;
float BedContrast;
float BedBrightness;

float3 bedLook(float3 c)
{
    // turned towards one hue, keeping how light and dark it is
    float light = dot(c, float3(0.2126, 0.7152, 0.0722));
    c = lerp(c, light * BedTone, BedHueStrength);
    c = light + (c - light) * BedSaturation;

    // contrast about a middling dark ground, then brightness
    c = 0.35 + (c - 0.35) * BedContrast;
    return saturate(c * BedBrightness);
}
