using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// DirectShow COM interop for video device enumeration.
    /// DirectShow finds virtual cameras (OBS, ManyCam, etc.) that
    /// MFEnumDeviceSources may miss.
    /// </summary>
    internal static class DShow
    {
        // CLSID_SystemDeviceEnum - the device enumerator
        public static readonly Guid CLSID_SystemDeviceEnum =
            new("62BE5D10-60EB-11D0-BD3B-00A0C911CE86");

        // CLSID_VideoInputDeviceCategory - all video capture devices
        public static readonly Guid CLSID_VideoInputDeviceCategory =
            new("860BB310-5D01-11D0-BD3B-00A0C911CE86");

        // CLSID_AudioInputDeviceCategory - all audio capture devices
        public static readonly Guid CLSID_AudioInputDeviceCategory =
            new("33D9A762-90C8-11D0-BD43-00A0C911CE86");

        public static readonly Guid IID_IPropertyBag = new("55272A00-42CB-11CE-8135-00AA004BB851");
    }

    // COM Interface: ICreateDevEnum
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("29840822-5B84-11D0-BD3B-00A0C911CE86")]
    internal partial interface ICreateDevEnum
    {
        [PreserveSig]
        int CreateClassEnumerator(
            ref Guid clsidDeviceClass,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IEnumMoniker>))] out IEnumMoniker? ppEnumMoniker,
            uint dwFlags);
    }

    // COM Interface: IEnumMoniker
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("00000102-0000-0000-C000-000000000046")]
    internal partial interface IEnumMoniker
    {
        [PreserveSig]
        int Next(uint celt, out IntPtr rgelt, out uint pceltFetched);      // asked for one at a time

        [PreserveSig] int Skip(uint celt);
        [PreserveSig] int Reset();
        [PreserveSig] int Clone([MarshalUsing(typeof(UniqueComInterfaceMarshaller<IEnumMoniker>))] out IEnumMoniker ppEnum);
    }

    // COM Interface: IMoniker (minimal - we only need BindToStorage for IPropertyBag)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("0000000F-0000-0000-C000-000000000046")]
    internal partial interface IMoniker
    {
        // IUnknown (implicit)
        // IPersist
        [PreserveSig] int GetClassID(out Guid pClassID);
        // IPersistStream (4 methods)
        [PreserveSig] int IsDirty();
        [PreserveSig] int Load(IntPtr pStm);
        [PreserveSig] int Save(IntPtr pStm, [MarshalAs(UnmanagedType.Bool)] bool fClearDirty);
        [PreserveSig] int GetSizeMax(out long pcbSize);
        // IMoniker
        [PreserveSig] int BindToObject(IntPtr pbc, IntPtr pmkToLeft, ref Guid riidResult, out IntPtr ppvResult);
        [PreserveSig] int BindToStorage(IntPtr pbc, IntPtr pmkToLeft, ref Guid riid, out IntPtr ppvObj);
        // Remaining IMoniker methods - we don't use them, but they exist in the vtable
        [PreserveSig] int Reduce(IntPtr pbc, uint dwReduceHowFar, ref IntPtr ppmkToLeft, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMoniker>))] out IMoniker ppmkReduced);
        [PreserveSig] int ComposeWith(IMoniker pmkRight, [MarshalAs(UnmanagedType.Bool)] bool fOnlyIfNotGeneric, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMoniker>))] out IMoniker ppmkComposite);
        [PreserveSig] int Enum([MarshalAs(UnmanagedType.Bool)] bool fForward, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IEnumMoniker>))] out IEnumMoniker ppenumMoniker);
        [PreserveSig] int IsEqual(IMoniker pmkOtherMoniker);
        [PreserveSig] int Hash(out uint pdwHash);
    }

    // COM Interface: IPropertyBag (used to read device FriendlyName and DevicePath)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("55272A00-42CB-11CE-8135-00AA004BB851")]
    internal partial interface IPropertyBag
    {
        [PreserveSig]
        int Read(
            string pszPropName,
            IntPtr pVar,
            IntPtr pErrorLog);

        [PreserveSig]
        int Write(
            string pszPropName,
            IntPtr pVar);
    }
}
