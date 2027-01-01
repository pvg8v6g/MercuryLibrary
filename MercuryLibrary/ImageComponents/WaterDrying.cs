namespace MercuryLibrary.ImageComponents;

/// <summary>
/// How wet something standing at a point is after the water there went down (see <see cref="Water.DryingAt"/>).
/// </summary>
/// <param name="Height">how far up it's still wet, above the floor, in the regions' units. 0 when it's dry</param>
/// <param name="Wetness">how wet it is where the water left it last (at the surface, or at the floor), 0 dry to 1 soaked.
/// Between there and Height it gets drier the higher up it is</param>
public readonly record struct WaterDrying(float Height, float Wetness)
{
    public bool IsDry => Height <= 0.0f || Wetness <= 0.0f;
}
