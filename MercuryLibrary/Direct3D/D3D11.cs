using System.Numerics;
using System.Runtime.InteropServices;

namespace MercuryLibrary.Direct3D;

/// <summary>
/// The few Direct3D 11 calls the library makes from C#, straight through the interfaces' method tables so it needs no
/// other package. The numbers are each method's place in its interface, counted as d3d11.h declares them. Every object
/// returned is released with <see cref="Release"/>.
/// </summary>
internal static unsafe class D3D11
{
    #region Constants

    public const uint FormatFloat4 = 2;
    public const uint FormatFloat3 = 6;
    public const uint FormatHalf4 = 10;
    public const uint FormatFloat2 = 16;
    public const uint FormatDepth32Stencil8Any = 19;
    public const uint FormatDepth32Stencil8 = 20;
    public const uint FormatDepth32Seen = 21;
    public const uint FormatRgba8 = 28;
    public const uint FormatRgba8Screen = 29;
    public const uint FormatBytes4 = 30;
    public const uint FormatAny32 = 39;
    public const uint FormatDepth32 = 40;
    public const uint FormatFloat1 = 41;
    public const uint FormatIndex32 = 42;
    public const uint FormatAny16 = 53;
    public const uint FormatDepth16 = 55;
    public const uint FormatDepth16Seen = 56;
    public const uint FormatBgra8 = 87;
    public const uint FormatBgra8Any = 90;
    public const uint FormatBgra8Screen = 91;

    public const uint UsageDefault = 0;
    public const uint UsageImmutable = 1;

    public const uint BindVertices = 0x1;
    public const uint BindIndices = 0x2;
    public const uint BindConstants = 0x4;
    public const uint BindShaderResource = 0x8;
    public const uint BindRenderTarget = 0x20;
    public const uint BindDepth = 0x40;

    public const uint MiscGenerateMips = 0x1;

    public const uint MiscCube = 0x4;

    public const uint AddressWrap = 1;
    public const uint AddressClamp = 3;

    public const uint CullNone = 1;
    public const uint CullFront = 2;
    public const uint CullBack = 3;

    public const uint CompareLess = 2;
    public const uint CompareEqual = 3;
    public const uint CompareLessEqual = 4;
    public const uint CompareGreater = 5;
    public const uint CompareNotEqual = 6;
    public const uint CompareAlways = 8;

    public const uint BlendOne = 2;
    public const uint BlendSourceAlpha = 5;
    public const uint BlendInverseSourceAlpha = 6;
    public const uint BlendSecondColor = 16;

    private const uint FilterLinear = 0x15;
    private const uint FilterPoint = 0;
    private const uint FilterCompareLinear = 0x94;
    private const uint SdkVersion = 7;
    private const uint FilterAnisotropic = 0x55;
    private const uint TopologyTriangles = 4;

    #endregion

    #region Structures

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferDesc
    {
        public uint ByteWidth, Usage, BindFlags, CpuAccess, Misc, StructureStride;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct TextureDesc
    {
        public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, Misc;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SubresourceData
    {
        public void* Data;
        public uint RowPitch, SlicePitch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InputElement
    {
        public byte* Semantic;
        public uint SemanticIndex, Format, Slot, Offset, SlotClass, StepRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RasterizerDesc
    {
        public uint FillMode, CullMode;
        public int FrontCounterClockwise, DepthBias;
        public float DepthBiasClamp, SlopeScaledDepthBias;
        public int DepthClip, Scissor, Multisample, AntialiasedLine;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SamplerDesc
    {
        public uint Filter, AddressU, AddressV, AddressW;
        public float MipBias;
        public uint MaxAnisotropy, Comparison;
        public Vector4 Border;
        public float MinLod, MaxLod;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Viewport
    {
        public float X, Y, Width, Height, MinDepth, MaxDepth;
    }

    /// <summary>One thing a vertex shader is given for every point, or for every copy of what's drawn.</summary>
    public readonly record struct Element(string Semantic, uint Format, uint Offset, bool IsPerCopy = false);

    [StructLayout(LayoutKind.Sequential)]
    private struct ViewDesc
    {
        public uint Format, Dimension, First, Count, Third, Fourth;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StencilSide
    {
        public uint Fail, DepthFail, Pass, Compare;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DepthStencilDesc
    {
        public int DepthOn;
        public uint DepthWrite, DepthCompare;
        public int StencilOn;
        public byte ReadMask, WriteMask;
        public StencilSide Front, Back;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendDesc
    {
        public int AlphaToCoverage, Independent, On;
        public uint From, To, Operation, FromAlpha, ToAlpha, AlphaOperation;
        public byte WriteMask;
        private fixed byte _others[3 + (7 * 32)];
    }

    #endregion

    #region Device

    public static IntPtr CreateLayout(IntPtr device, byte[] vertexShader, params ReadOnlySpan<Element> elements)
    {
        var descs = stackalloc InputElement[elements.Length];
        var names = new IntPtr[elements.Length];
        try
        {
            for (var i = 0; i < elements.Length; i++)
            {
                var (semantic, format, offset, isPerCopy) = elements[i];
                names[i] = Marshal.StringToHGlobalAnsi(semantic);
                descs[i] = new InputElement { Semantic = (byte*) names[i], Format = format, Slot = isPerCopy ? 1u : 0, Offset = offset, SlotClass = isPerCopy ? 1u : 0, StepRate = isPerCopy ? 1u : 0 };
            }

            fixed (byte* code = vertexShader)
            {
                IntPtr result;
                Check(((delegate* unmanaged[Stdcall]<IntPtr, InputElement*, uint, void*, nuint, IntPtr*, int>) Method(device, 11))(
                    device, descs, (uint) elements.Length, code, (nuint) vertexShader.Length, &result));
                return result;
            }
        }
        finally
        {
            foreach (var name in names) Marshal.FreeHGlobal(name);
        }
    }

    // a view that reads a typeless texture as some format
    public static IntPtr CreateShaderResourceView(IntPtr device, IntPtr resource, uint format, bool isSampled = false)
    {
        var desc = new ViewDesc { Format = format, Dimension = isSampled ? 6u : 4, Count = 1 };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, IntPtr*, int>) Method(device, 7))(device, resource, &desc, &result));
        return result;
    }

    public static IntPtr CreateRenderTargetView(IntPtr device, IntPtr resource, uint format, bool isSampled)
    {
        var desc = new ViewDesc { Format = format, Dimension = isSampled ? 6u : 4 };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, IntPtr*, int>) Method(device, 9))(device, resource, &desc, &result));
        return result;
    }

    // a shader can read the depth at the same time when it's only read here as well
    public static IntPtr CreateDepthView(IntPtr device, IntPtr resource, uint format, bool isSampled = false, bool isDepthRead = false)
    {
        // the third number is the view's flags here
        var desc = new ViewDesc { Format = format, Dimension = isSampled ? 5u : 3, First = isDepthRead ? 1u : 0 };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, IntPtr*, int>) Method(device, 10))(device, resource, &desc, &result));
        return result;
    }

    // one picture of an array of them
    public static IntPtr CreateDepthView(IntPtr device, IntPtr resource, uint format, uint picture)
    {
        var desc = new ViewDesc { Format = format, Dimension = 4, Third = picture, Fourth = 1 };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, IntPtr*, int>) Method(device, 10))(device, resource, &desc, &result));
        return result;
    }

    // an array of cubes, six pictures each
    public static IntPtr CreateCubesView(IntPtr device, IntPtr resource, uint format, uint cubes)
    {
        var desc = new ViewDesc { Format = format, Dimension = 10, Count = 1, Fourth = cubes };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, IntPtr*, int>) Method(device, 7))(device, resource, &desc, &result));
        return result;
    }

    // solid triangles, counterclockwise ones seen from the front
    public static IntPtr CreateRasterizer(IntPtr device, uint cull)
    {
        var desc = new RasterizerDesc { FillMode = 3, CullMode = cull, FrontCounterClockwise = 1, DepthClip = 1, Multisample = 1 };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, RasterizerDesc*, IntPtr*, int>) Method(device, 22))(device, &desc, &result));
        return result;
    }

    // what's drawn puts its mark (see SetDepthState) in the stencil wherever it shows, and only shows where the one there compares
    public static IntPtr CreateDepthState(IntPtr device, bool isWritten, uint depth, uint mark)
    {
        var side = new StencilSide { Fail = 1, DepthFail = 1, Pass = 3, Compare = mark };
        var desc = new DepthStencilDesc { DepthOn = 1, DepthWrite = isWritten ? 1u : 0, DepthCompare = depth, StencilOn = 1, ReadMask = 255, WriteMask = 255, Front = side, Back = side };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, DepthStencilDesc*, IntPtr*, int>) Method(device, 21))(device, &desc, &result));
        return result;
    }

    // only the depth is written
    public static IntPtr CreateNoColor(IntPtr device) => CreateBlend(device, BlendOne, BlendOne, 0);

    public static IntPtr CreateBlend(IntPtr device, uint from, uint to, byte mask = 15)
    {
        var desc = new BlendDesc { On = 1, From = from, To = to, Operation = 1, FromAlpha = BlendOne, ToAlpha = BlendInverseSourceAlpha, AlphaOperation = 1, WriteMask = mask };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, BlendDesc*, IntPtr*, int>) Method(device, 20))(device, &desc, &result));
        return result;
    }

    // smooth, or with its pixels as they are
    public static IntPtr CreateSampler(IntPtr device, uint address, bool isSmooth) => CreateSampler(device, address, isSmooth ? FilterLinear : FilterPoint, 1);

    // tells how much of a spot is nearer than what's in a depth picture
    public static IntPtr CreateShadowSampler(IntPtr device) => CreateSampler(device, AddressClamp, FilterCompareLinear, CompareLessEqual);

    private static IntPtr CreateSampler(IntPtr device, uint address, uint filter, uint comparison)
    {
        var desc = new SamplerDesc { Filter = filter, AddressU = address, AddressV = address, AddressW = address, MaxAnisotropy = 1, Comparison = comparison, MaxLod = float.MaxValue };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, SamplerDesc*, IntPtr*, int>) Method(device, 23))(device, &desc, &result));
        return result;
    }

    public static bool CanSmooth(IntPtr device, uint format, uint samples)
    {
        uint levels;
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint*, int>) Method(device, 30))(device, format, samples, &levels) == 0 && levels > 0;
    }

    public static IntPtr CreateBuffer<T>(IntPtr device, ReadOnlySpan<T> data, uint bind, uint usage) where T : unmanaged
    {
        fixed (T* p = data)
        {
            var desc = new BufferDesc { ByteWidth = checked((uint) data.Length * (uint) sizeof(T)), Usage = usage, BindFlags = bind };
            var initial = new SubresourceData { Data = p };
            IntPtr result;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, BufferDesc*, SubresourceData*, IntPtr*, int>) Method(device, 3))(device, &desc, &initial, &result));
            return result;
        }
    }

    public static IntPtr CreateTexture(IntPtr device, TextureDesc desc)
    {
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, TextureDesc*, SubresourceData*, IntPtr*, int>) Method(device, 5))(device, &desc, null, &result));
        return result;
    }

    // one that's filled as it's made, every picture with its smaller copies, biggest first. It works on any thread
    public static IntPtr CreateTexture(IntPtr device, TextureDesc desc, IReadOnlyList<(byte[] Pixels, uint RowPitch)> levels)
    {
        var handles = new GCHandle[levels.Count];
        var parts = stackalloc SubresourceData[levels.Count];
        try
        {
            for (var i = 0; i < levels.Count; i++)
            {
                handles[i] = GCHandle.Alloc(levels[i].Pixels, GCHandleType.Pinned);
                parts[i] = new SubresourceData { Data = (void*) handles[i].AddrOfPinnedObject(), RowPitch = levels[i].RowPitch };
            }

            IntPtr result;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, TextureDesc*, SubresourceData*, IntPtr*, int>) Method(device, 5))(device, &desc, parts, &result));
            return result;
        }
        finally
        {
            foreach (var handle in handles)
                if (handle.IsAllocated) handle.Free();
        }
    }

    public static IntPtr CreateShaderResourceView(IntPtr device, IntPtr resource) => CreateView(device, resource, 7);

    public static IntPtr CreateRenderTargetView(IntPtr device, IntPtr resource) => CreateView(device, resource, 9);

    public static IntPtr CreateDepthView(IntPtr device, IntPtr resource) => CreateView(device, resource, 10);

    // vertices of a position and a normal, three floats each, and two floats more
    public static IntPtr CreateLandLayout(IntPtr device, byte[] vertexShader)
    {
        fixed (byte* position = "POSITION\0"u8, normal = "NORMAL\0"u8, borrowed = "BORROWED\0"u8, code = vertexShader)
        {
            var elements = stackalloc InputElement[3];
            elements[0] = new InputElement { Semantic = position, Format = FormatFloat3 };
            elements[1] = new InputElement { Semantic = normal, Format = FormatFloat3, Offset = 12 };
            elements[2] = new InputElement { Semantic = borrowed, Format = FormatFloat2, Offset = 24 };
            IntPtr result;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, InputElement*, uint, void*, nuint, IntPtr*, int>) Method(device, 11))(
                device, elements, 3, code, (nuint) vertexShader.Length, &result));
            return result;
        }
    }

    public static IntPtr CreateVertexShader(IntPtr device, byte[] code) => CreateShader(device, code, 12);

    public static IntPtr CreatePixelShader(IntPtr device, byte[] code) => CreateShader(device, code, 15);

    // solid triangles seen from both sides, with smooth edges on a multisampled target
    public static IntPtr CreateTwoSidedRasterizer(IntPtr device)
    {
        var desc = new RasterizerDesc { FillMode = 3, CullMode = 1, DepthClip = 1, Multisample = 1 };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, RasterizerDesc*, IntPtr*, int>) Method(device, 22))(device, &desc, &result));
        return result;
    }

    // stays sharp on ground seen at a low angle
    public static IntPtr CreateAnisotropicSampler(IntPtr device, uint address)
    {
        var desc = new SamplerDesc
        {
            Filter = FilterAnisotropic, AddressU = address, AddressV = address, AddressW = address, MaxAnisotropy = 8, Comparison = 1, MaxLod = float.MaxValue
        };
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, SamplerDesc*, IntPtr*, int>) Method(device, 23))(device, &desc, &result));
        return result;
    }

    public static IntPtr GetImmediateContext(IntPtr device)
    {
        IntPtr result;
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, void>) Method(device, 40))(device, &result);
        return result;
    }

    // a set of drawing state of our own, swapped in while we draw so Win2D's is never disturbed. The device is an ID3D11Device1
    public static IntPtr CreateContextState(IntPtr device1)
    {
        var level = ((delegate* unmanaged[Stdcall]<IntPtr, uint>) Method(device1, 37))(device1);
        var emulated = Direct3DInterop.Device1;
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint*, uint, uint, Guid*, uint*, IntPtr*, int>) Method(device1, 47))(
            device1, 0, &level, 1, SdkVersion, &emulated, null, &result));
        return result;
    }

    // ID3D11DeviceContext1, for SwapState
    public static IntPtr GetContext1(IntPtr context)
    {
        var iid = new Guid("bb2c6faa-b5fb-4082-8e6b-388b8cfa90e1");
        Check(Marshal.QueryInterface(context, in iid, out var result));
        return result;
    }

    private static IntPtr CreateView(IntPtr device, IntPtr resource, int method)
    {
        IntPtr result;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, IntPtr*, int>) Method(device, method))(device, resource, null, &result));
        return result;
    }

    private static IntPtr CreateShader(IntPtr device, byte[] code, int method)
    {
        fixed (byte* p = code)
        {
            IntPtr result;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, void*, nuint, IntPtr, IntPtr*, int>) Method(device, method))(
                device, p, (nuint) code.Length, IntPtr.Zero, &result));
            return result;
        }
    }

    #endregion

    #region Context

    public static void SetLayout(IntPtr context, IntPtr layout) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>) Method(context, 17))(context, layout);

    // no pixel shader writes depth only
    public static void SetShaders(IntPtr context, IntPtr vertexShader, IntPtr pixelShader)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, uint, void>) Method(context, 11))(context, vertexShader, null, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, uint, void>) Method(context, 9))(context, pixelShader, null, 0);
    }

    // for both the vertex and the pixel shader
    public static void SetConstants(IntPtr context, uint slot, IntPtr buffer)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 7))(context, slot, 1, &buffer);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 16))(context, slot, 1, &buffer);
    }

    public static void SetPicture(IntPtr context, uint slot, IntPtr view) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 8))(context, slot, 1, &view);

    public static void SetSampler(IntPtr context, uint slot, IntPtr sampler) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 10))(context, slot, 1, &sampler);

    public static void SetPoints(IntPtr context, uint slot, IntPtr points, uint stride)
    {
        uint offset = 0;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, uint*, uint*, void>) Method(context, 18))(context, slot, 1, &points, &stride, &offset);
    }

    public static void SetCorners(IntPtr context, IntPtr corners)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, void>) Method(context, 19))(context, corners, FormatIndex32, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, void>) Method(context, 24))(context, TopologyTriangles);
    }

    public static void SetRasterizer(IntPtr context, IntPtr rasterizer) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>) Method(context, 43))(context, rasterizer);

    public static void SetDepthState(IntPtr context, IntPtr state, uint mark) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>) Method(context, 36))(context, state, mark);

    // none draws as it is
    public static void SetBlend(IntPtr context, IntPtr blend) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, float*, uint, void>) Method(context, 35))(context, blend, null, uint.MaxValue);

    // no target draws depth only
    public static void SetTarget(IntPtr context, IntPtr target, IntPtr depth, uint width, uint height)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>) Method(context, 33))(context, target == IntPtr.Zero ? 0u : 1, &target, depth);
        var viewport = new Viewport { Width = width, Height = height, MaxDepth = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>) Method(context, 44))(context, 1, &viewport);
    }

    public static void ClearColor(IntPtr context, IntPtr target, Vector4 color) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Vector4*, void>) Method(context, 50))(context, target, &color);

    // the marks as well
    public static void ClearDepth(IntPtr context, IntPtr depth) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, float, byte, void>) Method(context, 53))(context, depth, 3, 1.0f, 0);

    public static void DrawCopies(IntPtr context, uint count, uint first, uint copies, uint firstCopy = 0) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, int, uint, void>) Method(context, 20))(context, count, copies, first, 0, firstCopy);

    // corners that only have a number, for a shader that places them itself
    public static void Draw(IntPtr context, uint count) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, void>) Method(context, 13))(context, count, 0);

    public static void Draw(IntPtr context, uint count, uint copies) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, void>) Method(context, 21))(context, count, copies, 0, 0);

    public static void DrawIndexed(IntPtr context, uint count, uint first) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int, void>) Method(context, 12))(context, count, first, 0);

    public static void Copy(IntPtr context, IntPtr to, IntPtr from) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>) Method(context, 47))(context, to, from);

    // what was let go only really goes once the card has been sent everything
    public static void Flush(IntPtr context) => ((delegate* unmanaged[Stdcall]<IntPtr, void>) Method(context, 111))(context);

    public static void ClearState(IntPtr context) => ((delegate* unmanaged[Stdcall]<IntPtr, void>) Method(context, 110))(context);

    // puts one set of state in place of another and hands back the one that was there. Release what's returned
    public static IntPtr SwapState(IntPtr context1, IntPtr state)
    {
        IntPtr previous;
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, void>) Method(context1, 131))(context1, state, &previous);
        return previous;
    }

    public static void SetShaders(IntPtr context, IntPtr layout, IntPtr vertexShader, IntPtr pixelShader, IntPtr constants)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>) Method(context, 17))(context, layout);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, uint, void>) Method(context, 11))(context, vertexShader, null, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void*, uint, void>) Method(context, 9))(context, pixelShader, null, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 7))(context, 0, 1, &constants);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 16))(context, 0, 1, &constants);
    }

    public static void SetTexture(IntPtr context, uint slot, IntPtr view, IntPtr sampler)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 8))(context, slot, 1, &view);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>) Method(context, 10))(context, slot, 1, &sampler);
    }

    public static void SetTriangles(IntPtr context, IntPtr vertices, uint stride, IntPtr indices)
    {
        uint offset = 0;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, uint*, uint*, void>) Method(context, 18))(context, 0, 1, &vertices, &stride, &offset);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, void>) Method(context, 19))(context, indices, FormatIndex32, 0);
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, void>) Method(context, 24))(context, TopologyTriangles);
    }

    public static void SetTarget(IntPtr context, IntPtr target, IntPtr depth, IntPtr rasterizer, uint width, uint height)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>) Method(context, 33))(context, 1, &target, depth);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>) Method(context, 43))(context, rasterizer);
        var viewport = new Viewport { Width = width, Height = height, MaxDepth = 1 };
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>) Method(context, 44))(context, 1, &viewport);
    }

    public static void Clear(IntPtr context, IntPtr target, IntPtr depth, Vector4 color)
    {
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Vector4*, void>) Method(context, 50))(context, target, &color);
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, float, byte, void>) Method(context, 53))(context, depth, 1, 1.0f, 0);
    }

    public static void DrawIndexed(IntPtr context, uint count) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int, void>) Method(context, 12))(context, count, 0, 0);

    // rowPitch is the bytes in a row of a texture; a buffer has none. The part is one picture of an array of them
    public static void Update<T>(IntPtr context, IntPtr resource, ReadOnlySpan<T> data, uint rowPitch = 0, uint part = 0) where T : unmanaged
    {
        if (data.IsEmpty) return;

        fixed (T* p = data)
        {
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void*, void*, uint, uint, void>) Method(context, 48))(context, resource, part, null, p, rowPitch, 0);
        }
    }

    public static void GenerateMips(IntPtr context, IntPtr view) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>) Method(context, 54))(context, view);

    // a multisampled texture averaged down onto a plain one of the same size
    public static void Resolve(IntPtr context, IntPtr to, IntPtr from, uint format) =>
        ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, IntPtr, uint, uint, void>) Method(context, 57))(context, to, 0, from, 0, format);

    #endregion

    #region Methods

    public static void Release(ref IntPtr unknown)
    {
        if (unknown != IntPtr.Zero) Marshal.Release(unknown);
        unknown = IntPtr.Zero;
    }

    private static IntPtr Method(IntPtr unknown, int index) => (*(IntPtr**) unknown)[index];

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    #endregion
}
