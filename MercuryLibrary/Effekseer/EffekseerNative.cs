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
    public static partial void Draw(IntPtr context, int handle, float x, float y, int mirror, float referenceHeight);

    [LibraryImport(Dll, EntryPoint = "efk_end")]
    public static partial void End(IntPtr context);
}
