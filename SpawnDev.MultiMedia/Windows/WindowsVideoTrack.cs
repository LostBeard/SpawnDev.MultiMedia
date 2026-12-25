using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// Windows video capture track using MediaFoundation IMFSourceReader.
    /// Captures frames from a real camera device and fires OnFrame events.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class WindowsVideoTrack : IVideoTrack
    {
        // MediaFoundation capture (hardware cameras)
        private IMFActivate? _activate;
        private IMFMediaSource? _mediaSource;
        private IMFSourceReader? _sourceReader;
        private Thread? _captureThread;

        // DirectShow capture (virtual cameras - OBS, Quest, etc.)
        private object? _dsGraphBuilder;
        private object? _dsCaptureGraphBuilder;
        private object? _dsGrabberComObject; // SampleGrabber - one RCW, used as ISampleGrabber and IBaseFilter
        private object? _dsSourceFilter;
        private object? _dsNullRenderer;

        // Shared state
        private volatile bool _capturing;
        private bool _disposed;
        // Set when Dispose runs ON the capture thread (from an OnFrame handler): the capture loop is still
        // on that thread's stack, so it releases the COM objects itself when it unwinds.
        private volatile bool _releaseOnLoopExit;
        private bool _enabled = true;
        private string _readyState = "live";
        private string _contentHint = "";

        public string Id { get; }
        public string Kind => "video";
        public string Label { get; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public double FrameRate { get; private set; }

        public bool Enabled
        {
            get => _enabled;
            set => _enabled = value;
        }

        public bool Muted => false;
        public string ReadyState => _readyState;

        public string ContentHint
        {
            get => _contentHint;
            set => _contentHint = value;
        }

        public event Action? OnEnded;
        // Desktop capture has no mute signal: these never fire.
        public event Action? OnMute { add { } remove { } }
        public event Action? OnUnmute { add { } remove { } }
        public event Action<VideoFrame>? OnFrame;

        private VideoPixelFormat _outputFormat = VideoPixelFormat.BGRA;
        private int _stride;

        private WindowsVideoTrack(string label)
        {
            Id = Guid.NewGuid().ToString();
            Label = label;
        }

        /// <summary>
        /// Creates a video track from an MF activation object and starts capture.
        /// </summary>
        internal static WindowsVideoTrack CreateFromActivate(IMFActivate activate, string label, MediaTrackConstraints? constraints)
        {
            // Every native object is stored on the track as soon as it exists, so a failure part-way through
            // (a device that refuses a format, a graph that will not render) releases what was already built
            // instead of abandoning it - and, once the capture thread is running, stops that thread too.
            var track = new WindowsVideoTrack(label);
            try
            {
                return CreateFromActivateCore(track, activate, constraints);
            }
            catch
            {
                track.Dispose();
                throw;
            }
        }

        private static WindowsVideoTrack CreateFromActivateCore(WindowsVideoTrack track, IMFActivate activate, MediaTrackConstraints? constraints)
        {
            var label = track.Label;
            track._activate = activate;

            // Activate the media source
            var iidMediaSource = MF.IID_IMFMediaSource;
            MF.ThrowOnFailure(activate.ActivateObject(ref iidMediaSource, out var source));
            track._mediaSource = Com.Take<IMFMediaSource>(source);

            // Create source reader. It converts only when a format is asked for: without a wish the pictures come as the camera makes them, which costs nothing.
            var requestedFormat = constraints?.PixelFormat;
            IMFAttributes? options = null;
            try
            {
                if (requestedFormat != null)
                {
                    MF.ThrowOnFailure(MF.MFCreateAttributes(out options, 1));
                    var convert = MF.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
                    MF.ThrowOnFailure(options.SetUINT32(ref convert, 1));
                }
                MF.ThrowOnFailure(MF.MFCreateSourceReaderFromMediaSource(track._mediaSource, options, out track._sourceReader));
            }
            finally { Com.Release(options); }

            // The size and rate first: the camera's own mode that comes nearest to what is asked for
            if (constraints is { Width: not null } or { Height: not null } or { FrameRate: not null }) SelectMode(track._sourceReader, constraints);

            // Then the format, at that size
            if (requestedFormat != null)
            {
                var subtype = PixelFormatToMfSubtype(requestedFormat);
                MF.ThrowOnFailure(track._sourceReader.GetCurrentMediaType(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out var mode));
                MF.ThrowOnFailure(MF.MFCreateMediaType(out var outputType));
                try
                {
                    var majorTypeKey = MF.MF_MT_MAJOR_TYPE; var videoType = MF.MFMediaType_Video; var subtypeKey = MF.MF_MT_SUBTYPE; var sizeKey = MF.MF_MT_FRAME_SIZE; var rateKey = MF.MF_MT_FRAME_RATE;
                    MF.ThrowOnFailure(outputType.SetGUID(ref majorTypeKey, ref videoType));
                    MF.ThrowOnFailure(outputType.SetGUID(ref subtypeKey, ref subtype));
                    if (mode.GetUINT64(ref sizeKey, out var size) >= 0) outputType.SetUINT64(ref sizeKey, size);
                    if (mode.GetUINT64(ref rateKey, out var rate) >= 0) outputType.SetUINT64(ref rateKey, rate);
                    // refused: the pictures stay as the camera makes them, and the track says which that is
                    track._sourceReader.SetCurrentMediaType(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, outputType);
                }
                finally
                {
                    Com.Release(outputType);
                    Com.Release(mode);
                }
            }

            // What it is now, whatever was asked for
            track.ReadCurrentFormat();

            // Start capture thread
            track._capturing = true;
            track._captureThread = new Thread(track.CaptureLoop)
            {
                IsBackground = true,
                Name = $"MF_Capture_{label}",
            };
            track._captureThread.Start();

            return track;
        }

        /// <summary>Sets the camera to the mode that is nearest to the wish (<see cref="CameraMode.Nearest"/>).</summary>
        private static void SelectMode(IMFSourceReader reader, MediaTrackConstraints wish)
        {
            var types = new List<IMFMediaType>(); var modes = new List<CameraMode>();
            try
            {
                for (uint i = 0; reader.GetNativeMediaType(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, i, out var type) >= 0; i++)
                {
                    types.Add(type); var sizeKey = MF.MF_MT_FRAME_SIZE; var rateKey = MF.MF_MT_FRAME_RATE; var subtypeKey = MF.MF_MT_SUBTYPE; int width = 0, height = 0; double rate = 30;
                    if (type.GetUINT64(ref sizeKey, out var size) >= 0) MF.UnpackFrameSize(size, out width, out height);
                    if (type.GetUINT64(ref rateKey, out var packed) >= 0) { MF.UnpackFrameRate(packed, out var n, out var d); if (d > 0) rate = (double)n / d; }
                    modes.Add(new CameraMode(width, height, rate, type.GetGUID(ref subtypeKey, out var subtype) >= 0 ? MF.SubtypeToPixelFormat(subtype) : null));
                }
                if (CameraMode.Nearest(modes, wish) is int nearest and >= 0) MF.ThrowOnFailure(reader.SetCurrentMediaType(MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, types[nearest]));
            }
            finally { foreach (var type in types) Com.Release(type); }
        }

        /// <summary>
        /// Creates a video track from a DirectShow moniker using a full capture graph.
        /// For virtual cameras (OBS, ManyCam, Quest) that are DirectShow-only.
        /// Builds: Source -> SampleGrabber -> NullRenderer, with BufferCB callback for frames.
        /// </summary>
        internal static WindowsVideoTrack CreateFromDirectShowMoniker(object monikerObj, string label, MediaTrackConstraints? constraints)
        {
            // Every native object is stored on the track as soon as it exists, so a failure part-way through
            // (a device that refuses a format, a graph that will not render) releases what was already built
            // instead of abandoning it - and, once the capture thread is running, stops that thread too.
            var track = new WindowsVideoTrack(label);
            try
            {
                return CreateFromDirectShowMonikerCore(track, monikerObj, constraints);
            }
            catch
            {
                track.Dispose();
                throw;
            }
        }

        private static WindowsVideoTrack CreateFromDirectShowMonikerCore(WindowsVideoTrack track, object monikerObj, MediaTrackConstraints? constraints)
        {
            var label = track.Label;
            var moniker = (IMoniker)monikerObj;

            // Step 1: Bind moniker to IBaseFilter (the DirectShow source filter)
            var iidBaseFilter = DSCapture.IID_IBaseFilter;
            var hr = moniker.BindToObject(IntPtr.Zero, IntPtr.Zero, ref iidBaseFilter, out var sourceObj);
            MF.ThrowOnFailure(hr);
            var sourceFilter = Com.Take<IBaseFilter>(sourceObj);
            track._dsSourceFilter = sourceFilter;

            // Step 2: Create FilterGraph -> IGraphBuilder
            var graph = Com.Create<IGraphBuilder>(DSCapture.CLSID_FilterGraph);
            track._dsGraphBuilder = graph;

            // Step 3: Create CaptureGraphBuilder2 and connect to graph
            var capBuilder = Com.Create<ICaptureGraphBuilder2>(DSCapture.CLSID_CaptureGraphBuilder2);
            track._dsCaptureGraphBuilder = capBuilder;
            MF.ThrowOnFailure(capBuilder.SetFiltergraph(graph));

            // Step 4: Create SampleGrabber and configure for RGB32 (BGRA in memory)
            var grabber = Com.Create<ISampleGrabber>(DSCapture.CLSID_SampleGrabber);
            track._dsGrabberComObject = grabber;
            var grabberFilter = (IBaseFilter)grabber;

            // Set media type - just Video major type, accept any subtype
            // DirectShow will negotiate the best format between source and grabber
            var mt = new DSAMMediaType
            {
                majorType = DSCapture.MEDIATYPE_Video,
            };
            grabber.SetMediaType(mt);

            // Step 5: Create NullRenderer (sink - discards rendered output)
            var nullRenderer = Com.Create<IBaseFilter>(DSCapture.CLSID_NullRenderer);
            track._dsNullRenderer = nullRenderer;

            // Step 6: Add all filters to the graph
            MF.ThrowOnFailure(graph.AddFilter(sourceFilter, "Source"));
            MF.ThrowOnFailure(graph.AddFilter(grabberFilter, "SampleGrabber"));
            MF.ThrowOnFailure(graph.AddFilter(nullRenderer, "NullRenderer"));

            // Step 7: RenderStream connects Source -> SampleGrabber -> NullRenderer
            unsafe
            {
                var capture = DSCapture.PIN_CATEGORY_CAPTURE;
                hr = capBuilder.RenderStream((IntPtr)(&capture), DSCapture.MEDIATYPE_Video, sourceFilter, grabberFilter, nullRenderer);
                // A camera made of software need not say which kind of pin it has (OBS's does not): then any pin that gives video
                if (hr < 0) hr = capBuilder.RenderStream(IntPtr.Zero, DSCapture.MEDIATYPE_Video, sourceFilter, grabberFilter, nullRenderer);
            }
            MF.ThrowOnFailure(hr);

            // Step 8: Read actual dimensions from the connected media type
            var connectedMt = new DSAMMediaType();
            hr = grabber.GetConnectedMediaType(ref connectedMt);
            // The builder can call it a success without the grabber in the way (OBS's camera while OBS is not running): that track would be live and never have a picture
            if (hr < 0) throw new COMException("The camera was opened, but gives no video.", hr);
            if (hr >= 0 && connectedMt.formatPtr != IntPtr.Zero)
            {
                try
                {
                    if (connectedMt.formatType == DSCapture.FORMAT_VideoInfo &&
                        connectedMt.formatSize >= Marshal.SizeOf<VIDEOINFOHEADER>())
                    {
                        var vih = Marshal.PtrToStructure<VIDEOINFOHEADER>(connectedMt.formatPtr);
                        track.Width = vih.bmiHeader.biWidth;
                        track.Height = Math.Abs(vih.bmiHeader.biHeight);
                        if (vih.AvgTimePerFrame > 0)
                            track.FrameRate = 10_000_000.0 / vih.AvgTimePerFrame;
                    }
                    else if (connectedMt.formatSize >= 72 + Marshal.SizeOf<BITMAPINFOHEADER>())
                    {
                        // VideoInfo2 or similar - bmiHeader at offset 72
                        var bmi = Marshal.PtrToStructure<BITMAPINFOHEADER>(connectedMt.formatPtr + 72);
                        track.Width = bmi.biWidth;
                        track.Height = Math.Abs(bmi.biHeight);
                    }
                }
                finally
                {
                    connectedMt.Free();
                }
            }

            if (track.Width == 0) track.Width = 640;
            if (track.Height == 0) track.Height = 480;
            if (track.FrameRate <= 0) track.FrameRate = 30;

            // Detect actual pixel format from connected media type subtype
            var fmtMt = new DSAMMediaType();
            if (grabber.GetConnectedMediaType(ref fmtMt) >= 0)
            {
                track._outputFormat = MF.SubtypeToPixelFormat(fmtMt.subType) ?? VideoPixelFormat.NV12;
                fmtMt.Free();
            }
            else
            {
                // Guess from frame size: NV12 = w*h*1.5, YUY2 = w*h*2, BGRA = w*h*4
                track._outputFormat = VideoPixelFormat.NV12;
            }

            // Step 9: Enable buffered sampling and configure callback
            // SetBufferSamples AFTER RenderStream (graph must be connected first)
            grabber.SetBufferSamples(true);
            grabber.SetOneShot(false);

            // Step 10: Start the capture graph and wait for Running state
            var mc = (IDShowMediaControl)graph;
            MF.ThrowOnFailure(mc.Run());

            // Wait for graph to actually enter Running state (not just transitioning)
            mc.GetState(3000, out _); // Block up to 3s for state transition

            track._capturing = true;

            // Step 11: Start polling thread to read buffered samples
            track._captureThread = new Thread(() => track.DirectShowCaptureLoop(grabber))
            {
                IsBackground = true,
                Name = $"DShow_Capture_{label}",
            };
            track._captureThread.Start();

            return track;
        }

        /// <summary>
        /// Polling loop for DirectShow capture. Reads buffered samples from the SampleGrabber.
        /// Used instead of ISampleGrabberCB callback which has COM marshaling issues in .NET.
        /// </summary>
        private void DirectShowCaptureLoop(ISampleGrabber grabber)
        {
            int targetIntervalMs = FrameRate > 0 ? (int)(1000.0 / FrameRate / 2) : 8; // Poll at 2x frame rate
            if (targetIntervalMs < 1) targetIntervalMs = 1;
            if (targetIntervalMs > 33) targetIntervalMs = 33;

            try
            {
                while (_capturing)
                {
                    Thread.Sleep(targetIntervalMs);

                    // Query the current buffer size
                    int bufferSize = 0;
                    var hr = grabber.GetCurrentBuffer(ref bufferSize, IntPtr.Zero);
                    if (hr < 0 || bufferSize <= 0) continue;
                    if (!_enabled || OnFrame == null) continue;

                    // Allocate and read the buffer
                    var bufferPtr = Marshal.AllocHGlobal(bufferSize);
                    try
                    {
                        hr = grabber.GetCurrentBuffer(ref bufferSize, bufferPtr);
                        if (hr >= 0 && bufferSize > 0)
                        {
                            var data = new byte[bufferSize];
                            Marshal.Copy(bufferPtr, data, 0, bufferSize);

                            var frame = new VideoFrame(
                                Width, Height, _outputFormat,
                                new ReadOnlyMemory<byte>(data),
                                DateTimeOffset.UtcNow.Ticks);

                            OnFrame.Invoke(frame);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(bufferPtr);
                    }
                }
            }
            catch (Exception)
            {
                // Capture ended
            }
            finally
            {
                if (_readyState == "live")
                {
                    _readyState = "ended";
                    OnEnded?.Invoke();
                }
                if (_releaseOnLoopExit)
                    ReleaseResources();
            }
        }

        private void ReadCurrentFormat()
        {
            if (_sourceReader == null) return;
            var hr = _sourceReader.GetCurrentMediaType(
                MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out var mediaType);
            if (hr < 0) return;

            try
            {
                // Frame size
                var frameSizeKey = MF.MF_MT_FRAME_SIZE;
                if (mediaType.GetUINT64(ref frameSizeKey, out var packedSize) >= 0)
                {
                    MF.UnpackFrameSize(packedSize, out var w, out var h);
                    Width = w;
                    Height = h;
                }

                // Format, by the name the pictures have now: RGBA for one is delivered as BGRA, Windows has no other
                var subtypeKey = MF.MF_MT_SUBTYPE;
                if (mediaType.GetGUID(ref subtypeKey, out var subtype) >= 0) _outputFormat = MF.SubtypeToPixelFormat(subtype) ?? VideoPixelFormat.NV12;
                var strideKey = MF.MF_MT_DEFAULT_STRIDE;
                _stride = mediaType.GetUINT32(ref strideKey, out var stride) >= 0 ? (int)stride : 0;

                // Frame rate
                var frameRateKey = MF.MF_MT_FRAME_RATE;
                if (mediaType.GetUINT64(ref frameRateKey, out var packedRate) >= 0)
                {
                    MF.UnpackFrameRate(packedRate, out var num, out var den);
                    FrameRate = den > 0 ? (double)num / den : 30;
                }
            }
            finally
            {
                Com.Release(mediaType);
            }
        }

        /// <summary>The picture's bytes without what a surface has around them: rows padded to a stride, rows below the last one, and an RGB picture that is stored from its last row up is turned over.</summary>
        private byte[] Picture(IntPtr from, int length)
        {
            int row = _outputFormat switch { VideoPixelFormat.NV12 or VideoPixelFormat.I420 => Width, VideoPixelFormat.YUY2 or VideoPixelFormat.UYVY => Width * 2, VideoPixelFormat.RGB24 => Width * 3, VideoPixelFormat.BGRA or VideoPixelFormat.RGBA => Width * 4, _ => 0 };
            bool planar = _outputFormat is VideoPixelFormat.NV12 or VideoPixelFormat.I420; int size = planar ? Width * Height * 3 / 2 : row * Height;
            byte[] data;
            if (row == 0 || length == size && _stride >= 0) { data = new byte[length]; Marshal.Copy(from, data, 0, length); return data; }      // as it is; MJPG is a file of any length
            data = new byte[size]; int stride = Math.Max(row, Math.Abs(_stride));
            if (length == size) stride = row;
            if (_outputFormat == VideoPixelFormat.I420 || (long)stride * (planar ? Height * 3 / 2 : Height) > length) { Marshal.Copy(from, data, 0, Math.Min(size, length)); return data; }
            int surfaceRows = planar ? Math.Max(Height, length * 2 / (3 * stride)) : Height;
            for (int y = 0; y < Height; y++) Marshal.Copy(from + (_stride < 0 && !planar ? Height - 1 - y : y) * stride, data, y * row, row);
            if (planar) for (int y = 0; y < Height / 2; y++) Marshal.Copy(from + (surfaceRows + y) * stride, data, (Height + y) * row, row);
            return data;
        }

        private void CaptureLoop()
        {
            try
            {
                while (_capturing && _sourceReader != null)
                {
                    var hr = _sourceReader.ReadSample(
                        MF.MF_SOURCE_READER_FIRST_VIDEO_STREAM,
                        0,
                        out _,
                        out var streamFlags,
                        out var timestamp,
                        out var sample);

                    if (hr < 0 || (streamFlags & MF.MF_SOURCE_READERF_ENDOFSTREAM) != 0)
                        break;

                    if ((streamFlags & MF.MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) != 0) ReadCurrentFormat();
                    if (sample == null) continue;

                    try
                    {
                        if (_enabled && OnFrame != null)
                        {
                            hr = sample.ConvertToContiguousBuffer(out var buffer);
                            if (hr >= 0 && buffer != null)
                            {
                                try
                                {
                                    hr = buffer.Lock(out var dataPtr, out _, out var dataLength);
                                    if (hr >= 0)
                                    {
                                        try
                                        {
                                            if (dataLength > 0)
                                            {
                                                var frame = new VideoFrame(
                                                    Width, Height, _outputFormat,
                                                    new ReadOnlyMemory<byte>(Picture(dataPtr, dataLength)),
                                                    timestamp);

                                                OnFrame.Invoke(frame);
                                            }
                                        }
                                        finally
                                        {
                                            buffer.Unlock();
                                        }
                                    }
                                }
                                finally
                                {
                                    Com.Release(buffer);
                                }
                            }
                        }
                    }
                    finally
                    {
                        Com.Release(sample);
                    }
                }
            }
            catch (Exception)
            {
                // Capture ended (device disconnected, etc.)
            }
            finally
            {
                if (_readyState == "live")
                {
                    _readyState = "ended";
                    OnEnded?.Invoke();
                }
                if (_releaseOnLoopExit)
                    ReleaseResources();
            }
        }

        public MediaTrackSettings GetSettings()
        {
            return new MediaTrackSettings
            {
                DeviceId = Id,
                Width = Width,
                Height = Height,
                FrameRate = FrameRate,
                PixelFormat = _outputFormat,
            };
        }

        public MediaTrackConstraints GetConstraints() => new MediaTrackConstraints();

        public Task ApplyConstraints(MediaTrackConstraints constraints)
        {
            // Changing resolution on a live source reader requires reconfiguration
            // For now, constraints are applied at creation time only
            return Task.CompletedTask;
        }

        public void Stop()
        {
            if (_readyState == "ended") return;
            _capturing = false;

            // Stop DirectShow graph if active
            if (_dsGraphBuilder is IDShowMediaControl mc)
            {
                try { mc.Stop(); } catch { }
            }

            _readyState = "ended";
            OnEnded?.Invoke();
        }

        public IMediaStreamTrack Clone()
        {
            // Clone returns a stub since we can't duplicate the hardware capture
            return new WindowsMediaStreamTrack(
                id: Guid.NewGuid().ToString(),
                kind: "video",
                label: Label);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _capturing = false;
            // Disposed from inside an OnFrame handler - OnFrame is raised on the capture thread, and an
            // awaiter's continuation (TaskCompletionSource.TrySetResult in the handler) runs inline right
            // there. Joining our own thread only times out, and releasing the graph here pulled the COM
            // objects out from under the capture loop still on this stack: "Internal CLR error
            // (0x80131506)", ~1 run in 6 of VideoCapture_ReceivesFrames (2026-09-23). The loop's finally
            // releases them once it has unwound.
            if (_captureThread != null && Thread.CurrentThread == _captureThread)
            {
                _releaseOnLoopExit = true;
                return;
            }
            _captureThread?.Join(2000);
            ReleaseResources();
        }

        /// <summary>
        /// Releases the Media Foundation / DirectShow objects. Idempotent (each field is nulled). Never
        /// called while the capture loop can still touch them: from Dispose after the loop has been
        /// joined, or by the loop itself on exit when Dispose ran on the capture thread.
        /// </summary>
        private void ReleaseResources()
        {
            // MediaFoundation cleanup
            if (_sourceReader != null)
            {
                Com.Release(_sourceReader);
                _sourceReader = null;
            }
            if (_mediaSource != null)
            {
                try { _mediaSource.Shutdown(); } catch { }
                Com.Release(_mediaSource);
                _mediaSource = null;
            }
            if (_activate != null)
            {
                try { _activate.ShutdownObject(); } catch { }
                Com.Release(_activate);
                _activate = null;
            }

            // DirectShow cleanup
            if (_dsGraphBuilder is IDShowMediaControl mc)
            {
                try { mc.Stop(); } catch { }
            }
            if (_dsGrabberComObject is ISampleGrabber sg)
            {
                try { sg.SetCallback(IntPtr.Zero, 1); } catch { }
            }
            if (_dsNullRenderer != null) { try { Com.Release(_dsNullRenderer); } catch { } _dsNullRenderer = null; }
            if (_dsGrabberComObject != null) { try { Com.Release(_dsGrabberComObject); } catch { } _dsGrabberComObject = null; }
            if (_dsSourceFilter != null) { try { Com.Release(_dsSourceFilter); } catch { } _dsSourceFilter = null; }
            if (_dsCaptureGraphBuilder != null) { try { Com.Release(_dsCaptureGraphBuilder); } catch { } _dsCaptureGraphBuilder = null; }
            if (_dsGraphBuilder != null) { try { Com.Release(_dsGraphBuilder); } catch { } _dsGraphBuilder = null; }

            // Brief delay to let COM fully release device handles
            Thread.Sleep(50);

            if (_readyState == "live")
            {
                _readyState = "ended";
                OnEnded?.Invoke();
            }
        }

        /// <summary>
        /// Maps our VideoPixelFormat to an MF subtype GUID for SetCurrentMediaType.
        /// </summary>
        private static Guid PixelFormatToMfSubtype(VideoPixelFormat? format) => format switch
        {
            VideoPixelFormat.NV12 => MF.MFVideoFormat_NV12,
            VideoPixelFormat.I420 => MF.MFVideoFormat_I420,
            VideoPixelFormat.YUY2 => MF.MFVideoFormat_YUY2,
            VideoPixelFormat.BGRA => MF.MFVideoFormat_RGB32,
            VideoPixelFormat.UYVY => MF.MFVideoFormat_UYVY,
            VideoPixelFormat.RGB24 => MF.MFVideoFormat_RGB24,
            VideoPixelFormat.MJPG => MF.MFVideoFormat_MJPG,
            _ => MF.MFVideoFormat_RGB32, // RGBA too: Windows has red and blue the other way round only
        };
    }
}
