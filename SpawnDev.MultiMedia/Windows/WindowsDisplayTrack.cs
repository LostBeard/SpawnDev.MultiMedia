using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// Windows screen capture track using DXGI Desktop Duplication.
    /// Captures the primary display as BGRA frames at the monitor's refresh rate.
    /// Available on Windows 8+ (DXGI 1.2).
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class WindowsDisplayTrack : IVideoTrack
    {
        private IntPtr _d3dDevice;
        private IntPtr _d3dContext;
        private IDXGIOutputDuplication? _duplication;
        private IntPtr _stagingTexture;

        private Thread? _captureThread;
        private volatile bool _capturing;
        private bool _disposed;
        // Set when Dispose runs ON the capture thread (from an OnFrame handler): the capture loop is still
        // on that thread's stack, so it releases the native objects itself when it unwinds.
        private volatile bool _releaseOnLoopExit;
        private bool _enabled = true;
        private string _readyState = "live";
        private string _contentHint = "detail";

        public string Id { get; }
        public string Kind => "video";
        public string Label { get; private set; }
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

        private WindowsDisplayTrack(string label)
        {
            Id = Guid.NewGuid().ToString();
            Label = label;
        }

        /// <summary>
        /// Creates a display capture track for the primary monitor.
        /// Sets up DXGI Desktop Duplication and starts the capture thread.
        /// </summary>
        internal static WindowsDisplayTrack Create(MediaTrackConstraints? constraints)
        {
            var track = new WindowsDisplayTrack("Screen Capture");
            // What exists already is let go when a later step fails
            try { track.Open(); }
            catch { track.Dispose(); throw; }

            // Start capture thread
            track._capturing = true;
            track._captureThread = new Thread(track.CaptureLoop)
            {
                IsBackground = true,
                Name = "DXGI_ScreenCapture",
            };
            track._captureThread.Start();

            return track;
        }

        /// <summary>Opens the primary monitor, on whichever adapter it hangs: a PC with two graphics chips has its monitor often at the one that is not the default, and only a device of that adapter may duplicate it.</summary>
        private unsafe void Open()
        {
            var iid = DXGI.IID_IDXGIFactory;
            MF.ThrowOnFailure(DXGI.CreateDXGIFactory1(ref iid, out var factory));
            IDXGIAdapter? adapter = null; IDXGIOutput? output = null;
            try
            {
                for (uint a = 0; factory.EnumAdapters(a, out var nextAdapter) >= 0 && nextAdapter != null; a++)
                {
                    bool keepAdapter = false, primary = false;
                    for (uint o = 0; !primary && nextAdapter.EnumOutputs(o, out var nextOutput) >= 0 && nextOutput != null; o++)
                    {
                        // the primary monitor is the one at (0, 0); any other that shows a part of the desktop will do until it is found
                        bool attached = nextOutput.GetDesc(out var d) >= 0 && d.AttachedToDesktop != 0; primary = attached && d.DesktopCoordinates.Left == 0 && d.DesktopCoordinates.Top == 0;
                        if (!attached || (output != null && !primary)) { Com.Release(nextOutput); continue; }
                        Com.Release(output); output = nextOutput; Label = $"Screen: {new string(d.DeviceName)}"; keepAdapter = true;
                    }
                    if (keepAdapter) { Com.Release(adapter); adapter = nextAdapter; } else Com.Release(nextAdapter);
                    if (primary) break;
                }
                if (adapter == null || output == null) throw new InvalidOperationException("No monitor shows the desktop. In a session without one (a service, a closed remote session) there is nothing to capture.");

                var adapterPointer = Com.Pointer(adapter);
                try
                {
                    MF.ThrowOnFailure(DXGI.D3D11CreateDevice(adapterPointer, DXGI.D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero, DXGI.D3D11_CREATE_DEVICE_BGRA_SUPPORT, IntPtr.Zero, 0, DXGI.D3D11_SDK_VERSION, out _d3dDevice, out _, out _d3dContext));
                }
                finally { Marshal.Release(adapterPointer); }

                MF.ThrowOnFailure(((IDXGIOutput1)output).DuplicateOutput(_d3dDevice, out var duplication));
                _duplication = duplication;
                duplication.GetDesc(out var desc);
                Width = (int)desc.ModeDesc.Width;
                Height = (int)desc.ModeDesc.Height;
                FrameRate = desc.ModeDesc.RefreshRate.Denominator > 0 ? (double)desc.ModeDesc.RefreshRate.Numerator / desc.ModeDesc.RefreshRate.Denominator : 60;
            }
            finally
            {
                Com.Release(output);
                Com.Release(adapter);
                Com.Release(factory);
            }

            // Staging texture for CPU readback
            MF.ThrowOnFailure(D3D11.CreateStagingTexture2D(_d3dDevice, (uint)Width, (uint)Height, DXGI.DXGI_FORMAT_B8G8R8A8_UNORM, out _stagingTexture));
        }

        private void CaptureLoop()
        {
            bool sent = false;
            try
            {
                while (_capturing && _duplication != null)
                {
                    // Acquire next frame with 100ms timeout
                    var hr = _duplication.AcquireNextFrame(100, out var frameInfo, out var resourcePtr);

                    if (hr == unchecked((int)0x887A0027)) // DXGI_ERROR_WAIT_TIMEOUT
                        continue;

                    if (hr < 0)
                    {
                        // Access lost (display mode change, etc.) - could try to recreate
                        break;
                    }

                    try
                    {
                        // Only when the picture changed (0: only the mouse moved), and somebody listens. The first one is sent as it is: a desktop where nothing moves would give none.
                        if ((frameInfo.LastPresentTime > 0 || !sent) && _enabled && OnFrame != null)
                        {
                            // QI to ID3D11Texture2D
                            var texIid = DXGI.IID_ID3D11Texture2D;
                            {
                                hr = Marshal.QueryInterface(resourcePtr, in texIid, out var texturePtr);
                                if (hr >= 0)
                                {
                                    try
                                    {
                                        // Copy GPU texture -> staging texture
                                        D3D11.CopyResource(_d3dContext, _stagingTexture, texturePtr);

                                        // Map staging texture for CPU read
                                        hr = D3D11.Map(_d3dContext, _stagingTexture, 0, DXGI.D3D11_MAP_READ, 0, out var mapped);
                                        if (hr >= 0)
                                        {
                                            try
                                            {
                                                var data = new byte[Width * Height * 4];
                                                if (mapped.RowPitch == (uint)(Width * 4))
                                                {
                                                    // Contiguous - single copy
                                                    Marshal.Copy(mapped.pData, data, 0, data.Length);
                                                }
                                                else
                                                {
                                                    // Stride mismatch - copy row by row
                                                    int rowBytes = Width * 4;
                                                    for (int y = 0; y < Height; y++)
                                                    {
                                                        Marshal.Copy(
                                                            mapped.pData + (int)(y * mapped.RowPitch),
                                                            data,
                                                            y * rowBytes,
                                                            rowBytes);
                                                    }
                                                }

                                                var frame = new VideoFrame(
                                                    Width, Height, VideoPixelFormat.BGRA,
                                                    new ReadOnlyMemory<byte>(data),
                                                    frameInfo.LastPresentTime);

                                                sent = true;
                                                OnFrame.Invoke(frame);
                                            }
                                            finally
                                            {
                                                D3D11.Unmap(_d3dContext, _stagingTexture, 0);
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        Marshal.Release(texturePtr);
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        if (resourcePtr != IntPtr.Zero) Marshal.Release(resourcePtr);
                        _duplication.ReleaseFrame();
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

        public MediaTrackSettings GetSettings()
        {
            return new MediaTrackSettings
            {
                DeviceId = Id,
                Width = Width,
                Height = Height,
                FrameRate = FrameRate,
                PixelFormat = VideoPixelFormat.BGRA,
            };
        }

        public MediaTrackConstraints GetConstraints() => new MediaTrackConstraints();

        public Task ApplyConstraints(MediaTrackConstraints constraints)
        {
            return Task.CompletedTask;
        }

        public void Stop()
        {
            if (_readyState == "ended") return;
            _capturing = false;
            _readyState = "ended";
            OnEnded?.Invoke();
        }

        public IMediaStreamTrack Clone()
        {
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
            // Disposed from inside an OnFrame handler (OnFrame is raised on the capture thread; an awaiter's
            // continuation runs inline there): joining our own thread only times out, and releasing the
            // duplication / D3D objects here pulls them out from under the capture loop still on this stack. Same bug as
            // WindowsVideoTrack (Internal CLR error 0x80131506, 2026-09-23). The loop releases them on exit.
            if (_captureThread != null && Thread.CurrentThread == _captureThread)
            {
                _releaseOnLoopExit = true;
                return;
            }
            _captureThread?.Join(2000);
            ReleaseResources();
        }

        /// <summary>
        /// Releases the native capture objects. Idempotent (each field is nulled). Never called while the
        /// capture loop can still touch them: from Dispose after the loop has been joined, or by the loop
        /// itself on exit when Dispose ran on the capture thread.
        /// </summary>
        private void ReleaseResources()
        {

            if (_duplication != null)
            {
                Com.Release(_duplication);
                _duplication = null;
            }

            if (_stagingTexture != IntPtr.Zero)
            {
                Marshal.Release(_stagingTexture);
                _stagingTexture = IntPtr.Zero;
            }

            if (_d3dContext != IntPtr.Zero)
            {
                Marshal.Release(_d3dContext);
                _d3dContext = IntPtr.Zero;
            }

            if (_d3dDevice != IntPtr.Zero)
            {
                Marshal.Release(_d3dDevice);
                _d3dDevice = IntPtr.Zero;
            }

            if (_readyState == "live")
            {
                _readyState = "ended";
                OnEnded?.Invoke();
            }
        }
    }
}
