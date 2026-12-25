using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// WASAPI COM interop definitions for audio capture and playback.
    /// Zero external NuGet dependencies - pure P/Invoke.
    /// </summary>
    internal static class WASAPI
    {
        public static readonly Guid CLSID_MMDeviceEnumerator =
            new("BCDE0395-E52F-467C-8E3D-C4579291692E");

        public const uint CLSCTX_ALL = 0x17;
        public const uint STGM_READ = 0x00000000;
        public const uint DEVICE_STATE_ACTIVE = 0x00000001;

        // What a device and an audio client are asked for
        public static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
        public static readonly Guid IID_IAudioCaptureClient = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
        public static readonly Guid IID_IAudioRenderClient = new("F294ACFC-3146-4483-A7BF-ADDCA7C260E2");

        // Stream flags
        public const uint AUDCLNT_STREAMFLAGS_EVENTCALLBACK = 0x00040000;

        // Buffer flags
        public const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x2;

        // Property keys
        public static readonly PROPERTYKEY PKEY_Device_FriendlyName = new()
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 14,
        };

        // Audio subformat GUIDs
        public static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT =
            new("00000003-0000-0010-8000-00AA00389B71");

        public static readonly Guid KSDATAFORMAT_SUBTYPE_PCM =
            new("00000001-0000-0010-8000-00AA00389B71");
    }

    internal enum EDataFlow : uint
    {
        eRender = 0,
        eCapture = 1,
        eAll = 2,
    }

    internal enum ERole : uint
    {
        eConsole = 0,
        eMultimedia = 1,
        eCommunications = 2,
    }

    internal enum AUDCLNT_SHAREMODE : uint
    {
        Shared = 0,
        Exclusive = 1,
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal partial struct PROPVARIANT
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public IntPtr pointerValue;
        public IntPtr padding;

        public string? GetString()
        {
            if (vt == 31 && pointerValue != IntPtr.Zero) // VT_LPWSTR
                return Marshal.PtrToStringUni(pointerValue);
            return null;
        }

        public void Clear()
        {
            PropVariantClear(ref this);
        }

        [LibraryImport("ole32.dll")]
        private static partial int PropVariantClear(ref PROPVARIANT pvar);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    // COM Interface: IMMDeviceEnumerator
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    internal partial interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(
            EDataFlow dataFlow,
            uint dwStateMask,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMMDeviceCollection>))] out IMMDeviceCollection ppDevices);

        [PreserveSig] int GetDefaultAudioEndpoint(
            EDataFlow dataFlow,
            ERole role,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMMDevice>))] out IMMDevice ppEndpoint);

        [PreserveSig] int GetDevice(
            string pwstrId,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMMDevice>))] out IMMDevice ppDevice);

        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    // COM Interface: IMMDeviceCollection
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    internal partial interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMMDevice>))] out IMMDevice ppDevice);
    }

    // COM Interface: IMMDevice
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    internal partial interface IMMDevice
    {
        [PreserveSig] int Activate(
            ref Guid iid,
            uint dwClsCtx,
            IntPtr pActivationParams,
            out IntPtr ppInterface);

        [PreserveSig] int OpenPropertyStore(
            uint stgmAccess,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IPropertyStore>))] out IPropertyStore ppProperties);

        [PreserveSig] int GetId(
            out string ppstrId);

        [PreserveSig] int GetState(out uint pdwState);
    }

    // COM Interface: IPropertyStore
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    internal partial interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT propvar);
        [PreserveSig] int Commit();
    }

    // COM Interface: IAudioClient
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    internal partial interface IAudioClient
    {
        [PreserveSig] int Initialize(
            AUDCLNT_SHAREMODE ShareMode,
            uint StreamFlags,
            long hnsBufferDuration,
            long hnsPeriodicity,
            IntPtr pFormat,
            IntPtr AudioSessionGuid);

        [PreserveSig] int GetBufferSize(out uint pNumBufferFrames);
        [PreserveSig] int GetStreamLatency(out long phnsLatency);
        [PreserveSig] int GetCurrentPadding(out uint pNumPaddingFrames);

        [PreserveSig] int IsFormatSupported(
            AUDCLNT_SHAREMODE ShareMode,
            IntPtr pFormat,
            out IntPtr ppClosestMatch);

        [PreserveSig] int GetMixFormat(out IntPtr ppDeviceFormat);

        [PreserveSig] int GetDevicePeriod(
            out long phnsDefaultDevicePeriod,
            out long phnsMinimumDevicePeriod);

        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr eventHandle);

        [PreserveSig] int GetService(
            ref Guid riid,
            out IntPtr ppv);
    }

    // COM Interface: IAudioCaptureClient
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
    internal partial interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(
            out IntPtr ppData,
            out uint pNumFramesToRead,
            out uint pdwFlags,
            out ulong pu64DevicePosition,
            out ulong pu64QPCPosition);

        [PreserveSig] int ReleaseBuffer(uint NumFramesRead);
        [PreserveSig] int GetNextPacketSize(out uint pNumFramesInNextPacket);
    }

    // COM Interface: IAudioRenderClient (for audio playback)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    internal partial interface IAudioRenderClient
    {
        [PreserveSig] int GetBuffer(uint NumFramesRequested, out IntPtr ppData);
        [PreserveSig] int ReleaseBuffer(uint NumFramesWritten, uint dwFlags);
    }
}
