using System.Runtime.InteropServices;

namespace MercuryLibrary.Effekseer;

// the calls into EffekseerBridge.dll (source and build scripts in the repository's Native folder)
internal static partial class EffekseerNative
{
    private const string Dll = "EffekseerBridge";

    [LibraryImport(Dll, EntryPoint = "efk_create")]
    public static partial IntPtr Create(IntPtr d3dDevice, int maxInstances, int maxSquares);

    [LibraryImport(Dll, EntryPoint = "efk_destroy")]
    public static partial void Destroy(IntPtr context);

    [LibraryImport(Dll, EntryPoint = "efk_load", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int Load(IntPtr context, string path);

    [LibraryImport(Dll, EntryPoint = "efk_unload")]
    public static partial void Unload(IntPtr context, int effectId);

    [LibraryImport(Dll, EntryPoint = "efk_screen_part_count")]
    public static partial int ScreenPartCount(IntPtr context, int effectId);

    [LibraryImport(Dll, EntryPoint = "efk_part_count")]
    public static partial int PartCount(IntPtr context, int effectId);

    [LibraryImport(Dll, EntryPoint = "efk_inspect_open", StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr InspectOpen(string path);

    [LibraryImport(Dll, EntryPoint = "efk_inspect_part_count")]
    public static partial int InspectPartCount(IntPtr inspection);

    [LibraryImport(Dll, EntryPoint = "efk_inspect_part", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int InspectPart(IntPtr inspection, int index, out int kind, out float size, out int count,
        out int screen, [Out] char[] texture, int textureLength);

    [LibraryImport(Dll, EntryPoint = "efk_inspect_close")]
    public static partial void InspectClose(IntPtr inspection);

    [LibraryImport(Dll, EntryPoint = "efk_length")]
    public static partial int Length(IntPtr context, int effectId);

    [LibraryImport(Dll, EntryPoint = "efk_play")]
    public static partial int Play(IntPtr context, int effectId);

    [LibraryImport(Dll, EntryPoint = "efk_stop")]
    public static partial void Stop(IntPtr context, int handle);

    [LibraryImport(Dll, EntryPoint = "efk_stop_all")]
    public static partial void StopAll(IntPtr context);

    [LibraryImport(Dll, EntryPoint = "efk_exists")]
    public static partial int Exists(IntPtr context, int handle);

    [LibraryImport(Dll, EntryPoint = "efk_set_transform")]
    public static partial void SetTransform(IntPtr context, int handle, float rotateX, float rotateY, float rotateZ, float scale);

    [LibraryImport(Dll, EntryPoint = "efk_set_speed")]
    public static partial void SetSpeed(IntPtr context, int handle, float speed);

    [LibraryImport(Dll, EntryPoint = "efk_set_paused")]
    public static partial void SetPaused(IntPtr context, int handle, int paused);

    [LibraryImport(Dll, EntryPoint = "efk_update")]
    public static partial void Update(IntPtr context, float frames);

    [LibraryImport(Dll, EntryPoint = "efk_instance_count")]
    public static partial int InstanceCount(IntPtr context);

    [LibraryImport(Dll, EntryPoint = "efk_begin")]
    public static partial int Begin(IntPtr context, IntPtr texture);

    [LibraryImport(Dll, EntryPoint = "efk_draw")]
    public static partial void Draw(IntPtr context, int handle, float x, float y, int mirror, float referenceHeight,
        int screenParts, float scale, int[]? hidden, int hiddenCount);

    [LibraryImport(Dll, EntryPoint = "efk_begin_scene")]
    public static partial int BeginScene(IntPtr context, IntPtr target, IntPtr depth, IntPtr picture, IntPtr seenDepth, int width, int height);

    [LibraryImport(Dll, EntryPoint = "efk_set_place")]
    public static partial void SetPlace(IntPtr context, int handle, ReadOnlySpan<float> place);

    [LibraryImport(Dll, EntryPoint = "efk_draw_scene")]
    public static partial void DrawScene(IntPtr context, int handle, ReadOnlySpan<float> view, ReadOnlySpan<float> projection, int isOnTop, int showScreenParts, float fade, int fadesAll, int[]? hidden, int hiddenCount);

    [LibraryImport(Dll, EntryPoint = "efk_end")]
    public static partial void End(IntPtr context);
}
