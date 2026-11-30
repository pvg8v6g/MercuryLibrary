using MercuryLibrary.Effekseer;

namespace MercuryLibrary.ImageComponents;

/// <summary>
/// The kind of thing one part of an Effekseer effect draws.
/// </summary>
public enum EffekseerPartKind
{
    Sprite = 2,
    Ribbon = 3,
    Ring = 4,
    Model = 5,
    Track = 6
}

/// <summary>
/// One drawn part of an Effekseer effect, to pick parts to leave out with EffekseerEffect.HiddenParts. Index is the
/// number HiddenParts takes. Texture is its first texture's path as the effect names it (empty for none), Size the
/// biggest it's drawn in the effect's own units (a ring's outer edge across; 0 when it can't be told), Count how many
/// of it the effect spawns, and IsScreenPart whether ScreenParts treats it as made to cover the whole screen.
/// </summary>
public record EffekseerPart(int Index, EffekseerPartKind Kind, string Texture, float Size, int Count, bool IsScreenPart)
{
    // the parts of an .efkefc, in the order HiddenParts numbers them. Reads the file only: no textures are loaded and
    // nothing needs to be drawing. Empty when the file can't be read
    public static IReadOnlyList<EffekseerPart> Read(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return [];

        var inspection = EffekseerNative.InspectOpen(path);
        if (inspection == IntPtr.Zero) return [];

        try
        {
            var parts = new List<EffekseerPart>();
            var texture = new char[260];
            var count = EffekseerNative.InspectPartCount(inspection);
            for (var i = 0; i < count; i++)
            {
                if (EffekseerNative.InspectPart(inspection, i, out var kind, out var size, out var spawns, out var screen, texture, texture.Length) == 0) continue;

                var length = Array.IndexOf(texture, '\0');
                parts.Add(new EffekseerPart(i, (EffekseerPartKind) kind, new string(texture, 0, length < 0 ? texture.Length : length), size, spawns, screen != 0));
            }

            return parts;
        }
        finally
        {
            EffekseerNative.InspectClose(inspection);
        }
    }
}
