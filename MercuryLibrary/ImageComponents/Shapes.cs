using System.Numerics;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// Tests on shapes given corner by corner (water region outlines, picture clips).
/// </summary>
internal static class Shapes
{
    // whether a point is inside the polygon (a ray to the right crosses its edge an odd number of times)
    public static bool Inside(IReadOnlyList<Vector2> polygon, float x, float y)
    {
        var inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            var a = polygon[i];
            var b = polygon[j];
            if ((a.Y > y) != (b.Y > y) && x < ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) + a.X) inside = !inside;
        }

        return inside;
    }
}
