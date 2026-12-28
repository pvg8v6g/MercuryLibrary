using System.Runtime.InteropServices;
using WinRT;

namespace MercuryLibrary.Direct3D;

/// <summary>
/// Gets at the Direct3D 11 objects under Win2D's own, so code can draw with Direct3D on the device Win2D already uses.
/// </summary>
internal static class Direct3DInterop
{
    #region Constants

    public static readonly Guid Device = new("db6f6ddb-ac77-4e88-8253-819df9bbf140");
    public static readonly Guid Device1 = new("a04bfb29-08ef-43d6-a49c-a9bdbdcbe686");
    public static readonly Guid Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    // Windows.Graphics.DirectX.Direct3D11.IDirect3DDxgiInterfaceAccess
    private static readonly Guid DxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");

    #endregion

    #region Methods

    // the Direct3D object under a Win2D one (its device, or a render target's texture). Release what's returned
    public static unsafe IntPtr GetDxgiInterface(object winrtObject, Guid iid)
    {
        var unknown = ((IWinRTObject) winrtObject).NativeObject.ThisPtr;
        var accessIid = DxgiInterfaceAccess;
        if (Marshal.QueryInterface(unknown, in accessIid, out var access) != 0) return IntPtr.Zero;

        try
        {
            // IDirect3DDxgiInterfaceAccess::GetInterface, the first method after IUnknown's three
            var getInterface = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>) (*(IntPtr**) access)[3];
            IntPtr result;
            return getInterface(access, &iid, &result) == 0 ? result : IntPtr.Zero;
        }
        finally
        {
            Marshal.Release(access);
        }
    }

    #endregion
}
