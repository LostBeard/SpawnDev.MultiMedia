using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// DirectShow COM interop for video capture graph pipeline.
    /// Used for virtual cameras (OBS, ManyCam, Quest) that are DirectShow-only
    /// and cannot be opened through MediaFoundation.
    /// Reference: D:\users\tj\Projects\_Usefull Code\DSFiltersNETSrc_v6_1\Sources\BaseClasses\DirectShow.cs
    /// </summary>
    internal static class DSCapture
    {
        // CLSIDs for CoCreateInstance
        public static readonly Guid CLSID_FilterGraph =
            new("E436EBB3-524F-11CE-9F53-0020AF0BA770");

        public static readonly Guid CLSID_CaptureGraphBuilder2 =
            new("BF87B6E1-8C27-11D0-B3F0-00AA003761C5");

        public static readonly Guid CLSID_SampleGrabber =
            new("C1F400A0-3F08-11D3-9F0B-006008039E37");

        public static readonly Guid CLSID_NullRenderer =
            new("C1F400A4-3F08-11D3-9F0B-006008039E37");

        // Pin category GUIDs (for RenderStream)
        public static readonly Guid PIN_CATEGORY_CAPTURE =
            new("FB6C4281-0353-11D1-905F-0000C0CC16BA");

        // Media type GUIDs
        public static readonly Guid MEDIATYPE_Video =
            new("73646976-0000-0010-8000-00AA00389B71");

        public static readonly Guid MEDIASUBTYPE_RGB32 =
            new("E436EB7E-524F-11CE-9F53-0020AF0BA770");

        // Format type GUIDs
        public static readonly Guid FORMAT_VideoInfo =
            new("05589F80-C356-11CE-BF01-00AA0055595A");

        public static readonly Guid FORMAT_VideoInfo2 =
            new("F72A76A0-EB0A-11D0-ACE4-0000C0CC16BA");

        // IBaseFilter IID (for BindToObject)
        public static readonly Guid IID_IBaseFilter =
            new("56A86895-0AD4-11CE-B03A-0020AF0BA770");
    }

    /// <summary>
    /// AM_MEDIA_TYPE structure.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DSAMMediaType
    {
        public Guid majorType;
        public Guid subType;
        public int fixedSizeSamples;      // BOOL
        public int temporalCompression;      // BOOL
        public int sampleSize;
        public Guid formatType;
        public IntPtr unkPtr;
        public int formatSize;
        public IntPtr formatPtr;

        public void Free()
        {
            if (formatPtr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(formatPtr);
                formatPtr = IntPtr.Zero;
            }
            if (unkPtr != IntPtr.Zero)
            {
                Marshal.Release(unkPtr);
                unkPtr = IntPtr.Zero;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public short biPlanes;
        public short biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct VIDEOINFOHEADER
    {
        // Source RECT (4 ints = 16 bytes)
        public int rcSourceLeft, rcSourceTop, rcSourceRight, rcSourceBottom;
        // Target RECT (4 ints = 16 bytes)
        public int rcTargetLeft, rcTargetTop, rcTargetRight, rcTargetBottom;
        public int dwBitRate;
        public int dwBitErrorRate;
        public long AvgTimePerFrame;
        public BITMAPINFOHEADER bmiHeader;
    }

    // IFilterGraph (base for IGraphBuilder)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("56A8689F-0AD4-11CE-B03A-0020AF0BA770")]
    internal partial interface IFilterGraph
    {
        [PreserveSig] int AddFilter(
            IBaseFilter pFilter,
            string pName);
        [PreserveSig] int RemoveFilter(IBaseFilter pFilter);
        [PreserveSig] int EnumFilters(out IntPtr ppEnum);
        [PreserveSig] int FindFilterByName(
            string pName,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IBaseFilter>))] out IBaseFilter ppFilter);
        [PreserveSig] int ConnectDirect(IntPtr ppinOut, IntPtr ppinIn,
            IntPtr pmt);
        [PreserveSig] int Reconnect(IntPtr ppin);
        [PreserveSig] int Disconnect(IntPtr ppin);
        [PreserveSig] int SetDefaultSyncSource();
    }

    // IGraphBuilder (extends IFilterGraph)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("56A868A9-0AD4-11CE-B03A-0020AF0BA770")]
    internal partial interface IGraphBuilder : IFilterGraph
    {
        [PreserveSig] int Connect(IntPtr ppinOut, IntPtr ppinIn);
        [PreserveSig] int Render(IntPtr ppinOut);
        [PreserveSig] int RenderFile(
            string lpcwstrFile,
            string? lpcwstrPlayList);
        [PreserveSig] int AddSourceFilter(
            string lpcwstrFileName,
            string lpcwstrFilterName,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IBaseFilter>))] out IBaseFilter ppFilter);
        [PreserveSig] int SetLogFile(IntPtr hFile);
        [PreserveSig] int Abort();
        [PreserveSig] int ShouldOperationContinue();
    }

    // IBaseFilter (minimal - we pass it around but don't call methods directly)
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("56A86895-0AD4-11CE-B03A-0020AF0BA770")]
    internal partial interface IBaseFilter
    {
        // IPersist
        [PreserveSig] int GetClassID(out Guid pClassID);
        // IMediaFilter
        [PreserveSig] int Stop();
        [PreserveSig] int Pause();
        [PreserveSig] int Run(long tStart);
        [PreserveSig] int GetState(int dwMilliSecsTimeout, out int filtState);
        [PreserveSig] int SetSyncSource(IntPtr pClock);
        [PreserveSig] int GetSyncSource(out IntPtr pClock);
        // IBaseFilter
        [PreserveSig] int EnumPins(out IntPtr ppEnum);
        [PreserveSig] int FindPin(
            string Id, out IntPtr ppPin);
        [PreserveSig] int QueryFilterInfo(IntPtr pInfo);
        [PreserveSig] int JoinFilterGraph(IntPtr pGraph,
            string? pName);
        [PreserveSig] int QueryVendorInfo(
            out string pVendorInfo);
    }

    // ICaptureGraphBuilder2
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("93E5A4E0-2D50-11D2-ABFA-00A0C9C6E38D")]
    internal partial interface ICaptureGraphBuilder2
    {
        [PreserveSig] int SetFiltergraph(IGraphBuilder pfg);
        [PreserveSig] int GetFiltergraph(out IntPtr ppfg);
        [PreserveSig] int SetOutputFileName(
            in Guid pType,
            string lpstrFile,
            [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IBaseFilter>))] out IBaseFilter ppbf,
            out IntPtr ppSink);
        [PreserveSig] int FindInterface(
            in Guid pCategory,
            in Guid pType,
            IBaseFilter pbf,
            in Guid riid,
            out IntPtr ppint);
        [PreserveSig] int RenderStream(
            IntPtr pPinCategory,
            in Guid MediaType,
            IBaseFilter pSource,
            IBaseFilter? pfCompressor,
            IBaseFilter? pfRenderer);
        [PreserveSig] int ControlStream(
            in Guid PinCategory,
            in Guid MediaType,
            IBaseFilter pFilter,
            long pstart, long pstop, short wStartCookie, short wStopCookie);
        [PreserveSig] int AllocCapFile(
            string lpstrFile, long dwlSize);
        [PreserveSig] int CopyCaptureFile(
            string lpwstrOld,
            string lpwstrNew,
            [MarshalAs(UnmanagedType.Bool)] bool fAllowEscAbort, IntPtr pFilter);
        [PreserveSig] int FindPin(
            IBaseFilter pSource,
            int pindir,
            in Guid PinCategory,
            in Guid MediaType,
            [MarshalAs(UnmanagedType.Bool)] bool fUnconnected,
            int ZeroBasedIndex, out IntPtr ppPin);
    }

    // ISampleGrabber
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("6B652FFF-11FE-4FCE-92AD-0266B5D7C78F")]
    internal partial interface ISampleGrabber
    {
        [PreserveSig] int SetOneShot([MarshalAs(UnmanagedType.Bool)] bool oneShot);
        [PreserveSig] int SetMediaType(in DSAMMediaType pmt);
        [PreserveSig] int GetConnectedMediaType(ref DSAMMediaType pmt);
        [PreserveSig] int SetBufferSamples([MarshalAs(UnmanagedType.Bool)] bool bufferThem);
        [PreserveSig] int GetCurrentBuffer(ref int pBufferSize, IntPtr pBuffer);
        [PreserveSig] int GetCurrentSample(IntPtr ppSample);
        [PreserveSig] int SetCallback(IntPtr pCallback, int whichMethodToCallback);
    }

    // ISampleGrabberCB: what the grabber calls for every sample
    [GeneratedComInterface(Options = ComInterfaceOptions.ManagedObjectWrapper), Guid("0579154A-2B53-4994-B0D0-E773148EFF85")]
    internal partial interface ISampleGrabberCB
    {
        [PreserveSig] int SampleCB(double sampleTime, IntPtr pSample);
        [PreserveSig] int BufferCB(double sampleTime, IntPtr pBuffer, int bufferLen);
    }

    /// <summary>Takes a picture from DirectShow's streaming thread and keeps the newest one until <see cref="Take"/> fetches it.</summary>
    [GeneratedComClass]
    internal sealed partial class GrabbedPictures : ISampleGrabberCB
    {
        readonly object _gate = new(); byte[]? _newest;

        /// <summary>The object as the grabber takes it, with a reference the caller has to release.</summary>
        public static unsafe IntPtr Pointer(GrabbedPictures pictures) => (IntPtr)ComInterfaceMarshaller<ISampleGrabberCB>.ConvertToUnmanaged(pictures);

        public int SampleCB(double sampleTime, IntPtr pSample) => 0;

        public int BufferCB(double sampleTime, IntPtr pBuffer, int bufferLen)
        {
            if (pBuffer == IntPtr.Zero || bufferLen <= 0) return 0;
            var data = new byte[bufferLen]; Marshal.Copy(pBuffer, data, 0, bufferLen);
            lock (_gate) { _newest = data; Monitor.Pulse(_gate); }
            return 0;
        }

        public bool Take(int milliseconds, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out byte[]? data)
        {
            lock (_gate) { if (_newest == null) Monitor.Wait(_gate, milliseconds); (data, _newest) = (_newest, null); return data != null; }
        }
    }

    // IMediaControl is a dual interface: the four functions of IDispatch come before its own
    [GeneratedComInterface(Options = ComInterfaceOptions.ComObjectWrapper, StringMarshalling = StringMarshalling.Utf16), Guid("56A868B1-0AD4-11CE-B03A-0020AF0BA770")]
    internal partial interface IDShowMediaControl
    {
        [PreserveSig] int GetTypeInfoCount_(out uint pctinfo);
        [PreserveSig] int GetTypeInfo_(uint iTInfo, uint lcid, out IntPtr ppTInfo);
        [PreserveSig] int GetIDsOfNames_(in Guid riid, IntPtr rgszNames, uint cNames, uint lcid, IntPtr rgDispId);
        [PreserveSig] int Invoke_(int dispIdMember, in Guid riid, uint lcid, ushort wFlags, IntPtr pDispParams, IntPtr pVarResult, IntPtr pExcepInfo, IntPtr puArgErr);
        [PreserveSig] int Run();
        [PreserveSig] int Pause();
        [PreserveSig] int Stop();
        [PreserveSig] int GetState(int msTimeout, out int pfs);
        [PreserveSig] int RenderFile(IntPtr strFilename);
        [PreserveSig] int AddSourceFilter(
            IntPtr strFilename,
            out IntPtr ppUnk);
        [PreserveSig] int get_FilterCollection(
            out IntPtr ppUnk);
        [PreserveSig] int get_RegFilterCollection(
            out IntPtr ppUnk);
        [PreserveSig] int StopWhenReady();
    }
}
