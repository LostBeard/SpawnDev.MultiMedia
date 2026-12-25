using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// DXGI + D3D11 COM interop for Desktop Duplication screen capture.
    /// Zero external NuGet dependencies - pure P/Invoke.
    /// </summary>
    internal static partial class DXGI
    {
        [LibraryImport("dxgi.dll")]
        public static partial int CreateDXGIFactory1(ref Guid riid, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IDXGIFactory>))] out IDXGIFactory ppFactory);

        [LibraryImport("d3d11.dll")]
        public static partial int D3D11CreateDevice(
            IntPtr pAdapter,
            int DriverType,
            IntPtr Software,
            uint Flags,
            IntPtr pFeatureLevels,
            uint FeatureLevels,
            uint SDKVersion,
            out IntPtr ppDevice,
            out int pFeatureLevel,
            out IntPtr ppImmediateContext);

        // D3D constants
        public const int D3D_DRIVER_TYPE_UNKNOWN = 0;      // the one to ask for with an adapter of one's own choice
        public const uint D3D11_SDK_VERSION = 7;
        public const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20;

        // D3D11_USAGE
        public const uint D3D11_USAGE_STAGING = 3;

        // D3D11_CPU_ACCESS
        public const uint D3D11_CPU_ACCESS_READ = 0x20000;

        // D3D11_MAP
        public const uint D3D11_MAP_READ = 1;

        // DXGI_FORMAT
        public const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;

        // Errors
        public const int DXGI_ERROR_ACCESS_LOST = unchecked((int)0x887A0026);
        public const int DXGI_ERROR_WAIT_TIMEOUT = unchecked((int)0x887A0027);

        // IIDs
        public static readonly Guid IID_IDXGIFactory = new("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
        public static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct DXGI_OUTPUT_DESC
    {
        /// <summary>WCHAR[32]: 64 bytes.</summary>
        public fixed char DeviceName[32];
        public RECT DesktopCoordinates;
        public int AttachedToDesktop;
        public int Rotation;
        public IntPtr Monitor;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left, Top, Right, Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_OUTDUPL_DESC
    {
        public DXGI_MODE_DESC ModeDesc;
        public int Rotation;
        public int DesktopImageInSystemMemory;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_MODE_DESC
    {
        public uint Width;
        public uint Height;
        public DXGI_RATIONAL RefreshRate;
        public uint Format;
        public uint ScanlineOrdering;
        public uint Scaling;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_RATIONAL
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_OUTDUPL_FRAME_INFO
    {
        public long LastPresentTime;
        public long LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced;
        public int ProtectedContentMaskedOut;
        public DXGI_OUTDUPL_POINTER_POSITION PointerPosition;
        public uint TotalMetadataBufferSize;
        public uint PointerShapeBufferSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_OUTDUPL_POINTER_POSITION
    {
        public POINT Position;
        public int Visible;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_TEXTURE2D_DESC
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public DXGI_SAMPLE_DESC SampleDesc;
        public uint Usage;
        public uint BindFlags;
        public uint CPUAccessFlags;
        public uint MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DXGI_SAMPLE_DESC
    {
        public uint Count;
        public uint Quality;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct D3D11_MAPPED_SUBRESOURCE
    {
        public IntPtr pData;
        public uint RowPitch;
        public uint DepthPitch;
    }

    // The order of the functions is the interface, those of the interface it extends come first, and every one of them that can fail says so by its return value ([PreserveSig]).

    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper), Guid("aec22fb8-76f3-4639-9be0-28eb43a67a2e")]
    internal partial interface IDXGIObject
    {
        [PreserveSig] int SetPrivateData(ref Guid Name, uint DataSize, IntPtr pData);
        [PreserveSig] int SetPrivateDataInterface(ref Guid Name, IntPtr pUnknown);
        [PreserveSig] int GetPrivateData(ref Guid Name, ref uint pDataSize, IntPtr pData);
        [PreserveSig] int GetParent(ref Guid riid, out IntPtr ppParent);
    }

    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper), Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369")]
    internal partial interface IDXGIFactory : IDXGIObject
    {
        /// <summary>DXGI_ERROR_NOT_FOUND after the last one.</summary>
        [PreserveSig] int EnumAdapters(uint Adapter, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IDXGIAdapter>))] out IDXGIAdapter? ppAdapter);
    }

    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper), Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0")]
    internal partial interface IDXGIAdapter : IDXGIObject
    {
        /// <summary>DXGI_ERROR_NOT_FOUND after the last one.</summary>
        [PreserveSig] int EnumOutputs(uint Output, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IDXGIOutput>))] out IDXGIOutput? ppOutput);
    }

    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper), Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa")]
    internal partial interface IDXGIOutput : IDXGIObject
    {
        [PreserveSig] int GetDesc(out DXGI_OUTPUT_DESC pDesc);
        [PreserveSig] int GetDisplayModeList(uint EnumFormat, uint Flags, ref uint pNumModes, IntPtr pDesc);
        [PreserveSig] int FindClosestMatchingMode(IntPtr pModeToMatch, IntPtr pClosestMatch, IntPtr pConcernedDevice);
        [PreserveSig] int WaitForVBlank();
        [PreserveSig] int TakeOwnership(IntPtr pDevice, int Exclusive);
        [PreserveSig] void ReleaseOwnership();
        [PreserveSig] int GetGammaControlCapabilities(IntPtr pGammaCaps);
        [PreserveSig] int SetGammaControl(IntPtr pArray);
        [PreserveSig] int GetGammaControl(IntPtr pArray);
        [PreserveSig] int SetDisplaySurface(IntPtr pScanoutSurface);
        [PreserveSig] int GetDisplaySurfaceData(IntPtr pDestination);
        [PreserveSig] int GetFrameStatistics(IntPtr pStats);
    }

    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper), Guid("00cddea8-939b-4b83-a340-a685226666cc")]
    internal partial interface IDXGIOutput1 : IDXGIOutput
    {
        [PreserveSig] int GetDisplayModeList1(uint EnumFormat, uint Flags, ref uint pNumModes, IntPtr pDesc);
        [PreserveSig] int FindClosestMatchingMode1(IntPtr pModeToMatch, IntPtr pClosestMatch, IntPtr pConcernedDevice);
        [PreserveSig] int GetDisplaySurfaceData1(IntPtr pDestination);
        /// <summary><paramref name="pDevice"/> has to be a device of the adapter this output belongs to.</summary>
        [PreserveSig] int DuplicateOutput(IntPtr pDevice, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IDXGIOutputDuplication>))] out IDXGIOutputDuplication ppOutputDuplication);
    }

    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper), Guid("191cfac3-a341-470d-b26e-a864f428319c")]
    internal partial interface IDXGIOutputDuplication : IDXGIObject
    {
        [PreserveSig] void GetDesc(out DXGI_OUTDUPL_DESC pDesc);
        [PreserveSig] int AcquireNextFrame(uint TimeoutInMilliseconds, out DXGI_OUTDUPL_FRAME_INFO pFrameInfo, out IntPtr ppDesktopResource);
        [PreserveSig] int GetFrameDirtyRects(uint DirtyRectsBufferSize, IntPtr pDirtyRectsBuffer, out uint pDirtyRectsBufferSizeRequired);
        [PreserveSig] int GetFrameMoveRects(uint MoveRectsBufferSize, IntPtr pMoveRectBuffer, out uint pMoveRectsBufferSizeRequired);
        [PreserveSig] int GetFramePointerShape(uint PointerShapeBufferSize, IntPtr pPointerShapeBuffer, out uint pPointerShapeBufferSizeRequired, IntPtr pPointerShapeInfo);
        [PreserveSig] int MapDesktopSurface(out D3D11_MAPPED_SUBRESOURCE pLockedRect);
        [PreserveSig] int UnMapDesktopSurface();
        [PreserveSig] int ReleaseFrame();
    }

    /// <summary>
    /// ID3D11Device - minimal surface needed for Desktop Duplication.
    /// We use raw vtable calls for CreateTexture2D since the COM interop
    /// for D3D11 structs is fragile via managed interfaces.
    /// </summary>
    internal static class D3D11
    {
        /// <summary>
        /// Create a staging texture for CPU readback of desktop frames.
        /// Uses raw vtable call to avoid COM interop struct marshaling issues.
        /// ID3D11Device::CreateTexture2D is vtable slot 5 (after IUnknown[3] + ID3D11Device starts at slot 3).
        /// Actually: IUnknown has 3, then ID3D11Device methods start. CreateBuffer=slot3, CreateTexture1D=slot4, CreateTexture2D=slot5.
        /// </summary>
        public static unsafe int CreateStagingTexture2D(IntPtr device, uint width, uint height, uint format, out IntPtr ppTexture)
        {
            ppTexture = IntPtr.Zero;
            var desc = new D3D11_TEXTURE2D_DESC
            {
                Width = width,
                Height = height,
                MipLevels = 1,
                ArraySize = 1,
                Format = format,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = DXGI.D3D11_USAGE_STAGING,
                BindFlags = 0,
                CPUAccessFlags = DXGI.D3D11_CPU_ACCESS_READ,
                MiscFlags = 0,
            };

            var vtable = Marshal.ReadIntPtr(device);
            // CreateTexture2D is at vtable index 5: [0]QI [1]AddRef [2]Release [3]CreateBuffer [4]CreateTexture1D [5]CreateTexture2D
            var createTexture2D = Marshal.ReadIntPtr(vtable, 5 * IntPtr.Size);

            fixed (IntPtr* ppTex = &ppTexture)
            {
                return ((delegate* unmanaged[Stdcall]<IntPtr, D3D11_TEXTURE2D_DESC*, IntPtr, IntPtr*, int>)createTexture2D)(
                    device, &desc, IntPtr.Zero, ppTex);
            }
        }

        /// <summary>
        /// ID3D11DeviceContext::CopyResource - copies entire texture.
        /// Vtable: IUnknown[3] + ID3D11DeviceContext methods. CopyResource is slot 47.
        /// </summary>
        public static unsafe void CopyResource(IntPtr context, IntPtr dst, IntPtr src)
        {
            var vtable = Marshal.ReadIntPtr(context);
            var copyResource = Marshal.ReadIntPtr(vtable, 47 * IntPtr.Size);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)copyResource)(context, dst, src);
        }

        /// <summary>
        /// ID3D11DeviceContext::Map - maps a subresource for CPU read.
        /// Vtable slot 14.
        /// </summary>
        public static unsafe int Map(IntPtr context, IntPtr resource, uint subresource, uint mapType, uint mapFlags, out D3D11_MAPPED_SUBRESOURCE mapped)
        {
            mapped = default;
            var vtable = Marshal.ReadIntPtr(context);
            var mapFn = Marshal.ReadIntPtr(vtable, 14 * IntPtr.Size);
            fixed (D3D11_MAPPED_SUBRESOURCE* pMapped = &mapped)
            {
                return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, D3D11_MAPPED_SUBRESOURCE*, int>)mapFn)(
                    context, resource, subresource, mapType, mapFlags, pMapped);
            }
        }

        /// <summary>
        /// ID3D11DeviceContext::Unmap - unmaps a subresource.
        /// Vtable slot 15.
        /// </summary>
        public static unsafe void Unmap(IntPtr context, IntPtr resource, uint subresource)
        {
            var vtable = Marshal.ReadIntPtr(context);
            var unmapFn = Marshal.ReadIntPtr(vtable, 15 * IntPtr.Size);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)unmapFn)(context, resource, subresource);
        }
    }
}
