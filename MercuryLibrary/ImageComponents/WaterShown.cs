using System.Numerics;

namespace MercuryLibrary.ImageComponents;

/// <summary>A water as it is at one moment, see <see cref="Water.Shown"/>. Lengths are in map pixels, heights in levels.</summary>
/// <param name="Numbers">what the shader is given, by name</param>
/// <param name="Size">what the field, the levels and the wetness lie over</param>
/// <param name="Wet">none when everything is dry</param>
/// <param name="Waves">none while the water is still</param>
internal sealed record WaterShown(IReadOnlyList<WaterBody> Bodies, IReadOnlyDictionary<string, object> Numbers, Vector2 Size, int Columns, int Rows,
    Half[] Field, Half[] Levels, Half[]? Wet, byte[]? Waves, int WaveColumns, int WaveRows);

/// <summary>One body of water: its level, up to where it has left things wet, and the box it's in (left, top, right, bottom).</summary>
internal readonly record struct WaterBody(int Number, float Level, float WetTo, Vector4 Box);
