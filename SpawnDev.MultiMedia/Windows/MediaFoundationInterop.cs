using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// MediaFoundation COM interop definitions for camera capture.
    /// Zero external NuGet dependencies - pure P/Invoke.
    /// </summary>
    internal static partial class MF
    {
        // MF version constant
        public const uint MF_VERSION = 0x00020070;

        // Stream index constants
        public const uint MF_SOURCE_READER_FIRST_VIDEO_STREAM = 0xFFFFFFFC;
        public const uint MF_SOURCE_READER_FIRST_AUDIO_STREAM = 0xFFFFFFFD;

        /// <summary>Lets a source reader convert what the camera gives: MJPG to NV12, YUY2 to RGB32.</summary>
        public static readonly Guid MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING = new("FB394F3D-CCF1-42EE-BBB3-F9B845D5681D");

        // ReadSample stream flags
        public const uint MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED = 0x00000020;
        public const uint MF_SOURCE_READERF_ENDOFSTREAM = 0x00000010;
        public const uint MF_SOURCE_READERF_STREAMTICK = 0x00000100;

        public static readonly Guid IID_IMFMediaSource = new("279A808D-AEC7-40C8-9C6B-A6B492C78A66");

        // Attribute GUIDs
        public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE =
            new("C60AC5FE-252A-478F-A0EF-BC8FA5F7CAD3");

        public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID =
            new("8AC3587A-4AE7-42D8-99E0-0A6013EEF90F");

        public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_AUDCAP_GUID =
            new("14DD9A1C-7CFF-41BE-B1B9-BA1AC6ECB571");

        public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME =
            new("60D0E559-52F8-4FA2-BBCE-ACDB34A8EC01");

        public static readonly Guid MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_SYMBOLIC_LINK =
            new("58F0AAD8-22BF-4F8A-BB3D-D2C4978C6E2F");

        // Media type attribute GUIDs
        public static readonly Guid MF_MT_MAJOR_TYPE =
            new("48EBA18E-F8C9-4687-BF11-0A74C9F96A8F");

        public static readonly Guid MF_MT_SUBTYPE =
            new("F7E34C9A-42E8-4714-B74B-CB29D72C35E5");

        public static readonly Guid MF_MT_FRAME_SIZE =
            new("1652C33D-D6B2-4012-B834-72030849A37D");

        public static readonly Guid MF_MT_FRAME_RATE =
            new("C459A2E8-3D2C-4E44-B132-FEE5156C7BB0");

        public static readonly Guid MF_MT_DEFAULT_STRIDE =
            new("644B4E48-1E02-4516-B0EB-C01CA9D49AC6");

        // Media type major type GUIDs
        public static readonly Guid MFMediaType_Video =
            new("73646976-0000-0010-8000-00AA00389B71");

        public static readonly Guid MFMediaType_Audio =
            new("73647561-0000-0010-8000-00AA00389B71");

        // Video format GUIDs (FOURCC-based)
        public static readonly Guid MFVideoFormat_NV12 =
            new("3231564E-0000-0010-8000-00AA00389B71");

        public static readonly Guid MFVideoFormat_YUY2 =
            new("32595559-0000-0010-8000-00AA00389B71");

        public static readonly Guid MFVideoFormat_I420 =
            new("30323449-0000-0010-8000-00AA00389B71");

        public static readonly Guid MFVideoFormat_MJPG =
            new("47504A4D-0000-0010-8000-00AA00389B71");

        // RGB32 = BGRA in memory (D3DFMT_A8R8G8B8 = 21, but MF defines it as 22)
        public static readonly Guid MFVideoFormat_RGB32 =
            new("00000016-0000-0010-8000-00AA00389B71");

        public static readonly Guid MFVideoFormat_ARGB32 =
            new("00000015-0000-0010-8000-00AA00389B71");

        // P/Invoke - mfplat.dll
        [LibraryImport("mfplat.dll")]
        public static partial int MFStartup(uint version, uint dwFlags);

        [LibraryImport("mfplat.dll")]
        public static partial int MFShutdown();

        [LibraryImport("mfplat.dll")]
        public static partial int MFCreateAttributes(
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFAttributes>))] out IMFAttributes ppMFAttributes,
            uint cInitialSize);

        [LibraryImport("mfplat.dll")]
        public static partial int MFCreateMediaType(
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFMediaType>))] out IMFMediaType ppMFType);

        // P/Invoke - mf.dll
        [LibraryImport("mf.dll")]
        public static partial int MFEnumDeviceSources(
            IMFAttributes pAttributes,
            out IntPtr pppSourceActivate,
            out uint pcSourceActivate);

        // P/Invoke - mfreadwrite.dll
        [LibraryImport("mfreadwrite.dll")]
        public static partial int MFCreateSourceReaderFromMediaSource(
            IMFMediaSource pMediaSource,
            IMFAttributes? pAttributes,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFSourceReader>))] out IMFSourceReader ppSourceReader);

        // Helper: HRESULT check
        public static void ThrowOnFailure(int hr)
        {
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        }

        // Helper: unpack MF_MT_FRAME_SIZE (width in high 32, height in low 32)
        public static void UnpackFrameSize(long packed, out int width, out int height)
        {
            width = (int)(packed >> 32);
            height = (int)(packed & 0xFFFFFFFF);
        }

        // Helper: unpack MF_MT_FRAME_RATE (numerator in high 32, denominator in low 32)
        public static void UnpackFrameRate(long packed, out int numerator, out int denominator)
        {
            numerator = (int)(packed >> 32);
            denominator = (int)(packed & 0xFFFFFFFF);
        }

        // Additional MF/FOURCC format GUIDs
        public static readonly Guid MFVideoFormat_UYVY =
            new("59565955-0000-0010-8000-00AA00389B71");

        public static readonly Guid MFVideoFormat_RGB24 =
            new("00000014-0000-0010-8000-00AA00389B71");

        // DirectShow MEDIASUBTYPE GUIDs (different GUID scheme from MF FOURCC)
        public static readonly Guid MEDIASUBTYPE_RGB32_DS =
            new("E436EB7E-524F-11CE-9F53-0020AF0BA770");

        public static readonly Guid MEDIASUBTYPE_RGB24_DS =
            new("E436EB7D-524F-11CE-9F53-0020AF0BA770");

        // Helper: map MF or DirectShow subtype GUID to our VideoPixelFormat
        // Handles FOURCC-based GUIDs (MF + DirectShow shared) and DS-specific GUIDs
        public static VideoPixelFormat? SubtypeToPixelFormat(Guid subtype)
        {
            // FOURCC-based (shared between MF and DirectShow)
            if (subtype == MFVideoFormat_NV12) return VideoPixelFormat.NV12;
            if (subtype == MFVideoFormat_YUY2) return VideoPixelFormat.YUY2;
            if (subtype == MFVideoFormat_I420) return VideoPixelFormat.I420;
            if (subtype == MFVideoFormat_MJPG) return VideoPixelFormat.MJPG;
            if (subtype == MFVideoFormat_UYVY) return VideoPixelFormat.UYVY;
            // MF D3DFMT-based
            if (subtype == MFVideoFormat_RGB32) return VideoPixelFormat.BGRA;
            if (subtype == MFVideoFormat_ARGB32) return VideoPixelFormat.BGRA;
            if (subtype == MFVideoFormat_RGB24) return VideoPixelFormat.RGB24;
            // DirectShow-specific subtypes (non-FOURCC)
            if (subtype == MEDIASUBTYPE_RGB32_DS) return VideoPixelFormat.BGRA;
            if (subtype == MEDIASUBTYPE_RGB24_DS) return VideoPixelFormat.RGB24;
            return null;
        }
    }

    // COM Interface: IMFAttributes
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("2CD2D921-C447-44A7-A13C-4ADABFC247E3")]
    internal partial interface IMFAttributes
    {
        // We only declare the methods we use. COM vtable slots must be in order.
        // Methods 0-2 (IUnknown) are implicit.
        [PreserveSig] int GetItem(ref Guid guidKey, IntPtr pValue);
        [PreserveSig] int GetItemType(ref Guid guidKey, out uint pType);
        [PreserveSig] int CompareItem(ref Guid guidKey, IntPtr Value, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int Compare(IMFAttributes pTheirs, uint MatchType, [MarshalAs(UnmanagedType.Bool)] out bool pbResult);
        [PreserveSig] int GetUINT32(ref Guid guidKey, out uint punValue);
        [PreserveSig] int GetUINT64(ref Guid guidKey, out long punValue);
        [PreserveSig] int GetDouble(ref Guid guidKey, out double pfValue);
        [PreserveSig] int GetGUID(ref Guid guidKey, out Guid pguidValue);
        [PreserveSig] int GetStringLength(ref Guid guidKey, out uint pcchLength);
        [PreserveSig] int GetString(ref Guid guidKey, IntPtr pwszValue, uint cchBufSize, out uint pcchLength);
        [PreserveSig] int GetAllocatedString(ref Guid guidKey, out string ppwszValue, out uint pcchLength);
        [PreserveSig] int GetBlobSize(ref Guid guidKey, out uint pcbBlobSize);
        [PreserveSig] int GetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize, out uint pcbBlobSize);
        [PreserveSig] int GetAllocatedBlob(ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
        [PreserveSig] int GetUnknown(ref Guid guidKey, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int SetItem(ref Guid guidKey, IntPtr Value);
        [PreserveSig] int DeleteItem(ref Guid guidKey);
        [PreserveSig] int DeleteAllItems();
        [PreserveSig] int SetUINT32(ref Guid guidKey, uint unValue);
        [PreserveSig] int SetUINT64(ref Guid guidKey, long unValue);
        [PreserveSig] int SetDouble(ref Guid guidKey, double fValue);
        [PreserveSig] int SetGUID(ref Guid guidKey, ref Guid guidValue);
        [PreserveSig] int SetString(ref Guid guidKey, string wszValue);
        [PreserveSig] int SetBlob(ref Guid guidKey, IntPtr pBuf, uint cbBufSize);
        [PreserveSig] int SetUnknown(ref Guid guidKey, IntPtr pUnknown);
        [PreserveSig] int LockStore();
        [PreserveSig] int UnlockStore();
        [PreserveSig] int GetCount(out uint pcItems);
        [PreserveSig] int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
        [PreserveSig] int CopyAllItems(IMFAttributes pDest);
    }

    // COM Interface: IMFMediaType (extends IMFAttributes)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("44AE0FA8-EA31-4109-8D2E-4CAE4997C555")]
    internal partial interface IMFMediaType : IMFAttributes
    {
        [PreserveSig] int GetMajorType(out Guid pguidMajorType);
        [PreserveSig] int IsCompressedFormat([MarshalAs(UnmanagedType.Bool)] out bool pfCompressed);
        [PreserveSig] int IsEqual(IMFMediaType pIMediaType, out uint pdwFlags);
        [PreserveSig] int GetRepresentation(Guid guidRepresentation, out IntPtr ppvRepresentation);
        [PreserveSig] int FreeRepresentation(Guid guidRepresentation, IntPtr pvRepresentation);
    }

    // COM Interface: IMFActivate (extends IMFAttributes)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("7FEE9E9A-4A89-47A6-899C-B6A53A70FB67")]
    internal partial interface IMFActivate : IMFAttributes
    {
        [PreserveSig] int ActivateObject(ref Guid riid, out IntPtr ppv);
        [PreserveSig] int ShutdownObject();
        [PreserveSig] int DetachObject();
    }

    // COM Interface: IMFMediaSource
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("279A808D-AEC7-40C8-9C6B-A6B492C78A66")]
    internal partial interface IMFMediaSource
    {
        // IMFMediaEventGenerator (4 methods) - we don't use these directly
        [PreserveSig] int placeholder_GetEvent();
        [PreserveSig] int placeholder_BeginGetEvent();
        [PreserveSig] int placeholder_EndGetEvent();
        [PreserveSig] int placeholder_QueueEvent();
        // IMFMediaSource specific
        [PreserveSig] int GetCharacteristics(out uint pdwCharacteristics);
        [PreserveSig] int CreatePresentationDescriptor(out IntPtr ppPresentationDescriptor);
        [PreserveSig] int Start(IntPtr pPresentationDescriptor, IntPtr pguidTimeFormat, IntPtr pvarStartPosition);
        [PreserveSig] int Stop();
        [PreserveSig] int Pause();
        [PreserveSig] int Shutdown();
    }

    // COM Interface: IMFSourceReader
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("70AE66F2-C809-4E4F-8915-BDCB406B7993")]
    internal partial interface IMFSourceReader
    {
        [PreserveSig] int GetStreamSelection(uint dwStreamIndex, [MarshalAs(UnmanagedType.Bool)] out bool pfSelected);
        [PreserveSig] int SetStreamSelection(uint dwStreamIndex, [MarshalAs(UnmanagedType.Bool)] bool fSelected);
        [PreserveSig] int GetNativeMediaType(uint dwStreamIndex, uint dwMediaTypeIndex, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFMediaType>))] out IMFMediaType ppMediaType);
        [PreserveSig] int GetCurrentMediaType(uint dwStreamIndex, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFMediaType>))] out IMFMediaType ppMediaType);
        [PreserveSig] int SetCurrentMediaType(uint dwStreamIndex, IntPtr pdwReserved, IMFMediaType pMediaType);
        [PreserveSig] int SetCurrentPosition(ref Guid guidTimeFormat, IntPtr varPosition);
        [PreserveSig] int ReadSample(uint dwStreamIndex, uint dwControlFlags, out uint pdwActualStreamIndex, out uint pdwStreamFlags, out long pllTimestamp, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFSample>))] out IMFSample? ppSample);
        [PreserveSig] int Flush(uint dwStreamIndex);
        [PreserveSig] int GetServiceForStream(uint dwStreamIndex, ref Guid guidService, ref Guid riid, out IntPtr ppvObject);
        [PreserveSig] int GetPresentationAttribute(uint dwStreamIndex, ref Guid guidAttribute, IntPtr pvarAttribute);
    }

    // COM Interface: IMFSample (extends IMFAttributes)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4")]
    internal partial interface IMFSample : IMFAttributes
    {
        [PreserveSig] int GetSampleFlags(out uint pdwSampleFlags);
        [PreserveSig] int SetSampleFlags(uint dwSampleFlags);
        [PreserveSig] int GetSampleTime(out long phnsSampleTime);
        [PreserveSig] int SetSampleTime(long hnsSampleTime);
        [PreserveSig] int GetSampleDuration(out long phnsSampleDuration);
        [PreserveSig] int SetSampleDuration(long hnsSampleDuration);
        [PreserveSig] int GetBufferCount(out uint pdwBufferCount);
        [PreserveSig] int GetBufferByIndex(uint dwIndex, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFMediaBuffer>))] out IMFMediaBuffer ppBuffer);
        [PreserveSig] int ConvertToContiguousBuffer([MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFMediaBuffer>))] out IMFMediaBuffer ppBuffer);
        [PreserveSig] int AddBuffer(IMFMediaBuffer pBuffer);
        [PreserveSig] int RemoveBufferByIndex(uint dwIndex);
        [PreserveSig] int RemoveAllBuffers();
        [PreserveSig] int GetTotalLength(out uint pcbTotalLength);
        [PreserveSig] int CopyToBuffer(IMFMediaBuffer pBuffer);
    }

    // COM Interface: IMFMediaBuffer
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("045FA593-8799-42B8-BC8D-8968C6453507")]
    internal partial interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr ppbBuffer, out int pcbMaxLength, out int pcbCurrentLength);
        [PreserveSig] int Unlock();
        [PreserveSig] int GetCurrentLength(out int pcbCurrentLength);
        [PreserveSig] int SetCurrentLength(int cbCurrentLength);
        [PreserveSig] int GetMaxLength(out int pcbMaxLength);
    }
}
