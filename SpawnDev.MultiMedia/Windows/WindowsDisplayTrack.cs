using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// Windows screen capture track using DXGI Desktop Duplication.
    /// Captures the primary display as BGRA frames at the monitor's refresh rate.
    /// Available on Windows 8+ (DXGI 1.2).
    /// Windows takes the desktop away for a while when the screen is locked, a prompt asks for an administrator, or the display mode changes: the track is
    /// <see cref="Muted"/> then and goes on by itself. After a change of the display mode the pictures, <see cref="Width"/> and <see cref="Height"/> have the new size.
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
        private readonly ManualResetEventSlim _stopping = new(false);      // ends a wait for the desktop at once
        private bool _disposed;
        private bool _enabled = true;
        private volatile bool _muted;
        private int _ended;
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

        /// <summary>True while Windows does not let the desktop be captured (locked, an administrator's prompt, a change of the display mode).</summary>
        public bool Muted => _muted;
        public string ReadyState => Volatile.Read(ref _ended) == 0 ? "live" : "ended";

        public string ContentHint
        {
            get => _contentHint;
            set => _contentHint = value;
        }

        public event Action? OnEnded;
        /// <summary>The desktop was taken away. Raised on the capture thread.</summary>
        public event Action? OnMute;
        /// <summary>The desktop is back, the next picture follows. Raised on the capture thread.</summary>
        public event Action? OnUnmute;
        public event Action<VideoFrame>? OnFrame;

        /// <summary>Test hook: while it says true, the desktop counts as taken away.</summary>
        internal Func<bool>? DesktopAway;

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
            if (DesktopAway?.Invoke() == true) throw new InvalidOperationException("Test: the desktop is away.");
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
            bool sent = false; int wait = 0; long tried = 0;
            try
            {
                while (_capturing)
                {
                    if (_duplication == null)
                    {
                        if (wait > 0 && _stopping.Wait(wait)) break;
                        // While another desktop is on the screen there is nothing to open. Every 15 seconds it is tried all the same: the capture decides, not this question.
                        if (!InputDesktop.IsOurs() && Environment.TickCount64 - tried < 15000) { wait = 100; continue; }
                        // Once more from the start, monitor and adapter too: either can be another one now. At once, then with longer waits up to a second.
                        wait = Math.Min(1000, wait * 2 + 50); tried = Environment.TickCount64;
                        try { Open(); sent = false; } catch (Exception) { ReleaseDesktop(); }
                        continue;
                    }

                    // Acquire next frame with 100ms timeout
                    DXGI_OUTDUPL_FRAME_INFO frameInfo = default; IntPtr resourcePtr = IntPtr.Zero;
                    var hr = DesktopAway?.Invoke() == true ? DXGI.DXGI_ERROR_ACCESS_LOST : _duplication.AcquireNextFrame(100, out frameInfo, out resourcePtr);

                    if (hr == DXGI.DXGI_ERROR_WAIT_TIMEOUT)
                        continue;

                    if (hr < 0)
                    {
                        // Mostly DXGI_ERROR_ACCESS_LOST: this duplication gives nothing any more, a new one will when the desktop is back
                        ReleaseDesktop(); tried = Environment.TickCount64;
                        if (!_muted) { _muted = true; OnMute?.Invoke(); }
                        continue;
                    }

                    // A picture, and not only a duplication: one that is opened while the desktop changes can be lost again before it gives any
                    wait = 0;
                    if (_muted) { _muted = false; OnUnmute?.Invoke(); }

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
                // The loop lets go what it used, however it ends: nobody else can do it while it may still be in a call
                ReleaseDesktop();
                End();
            }
        }

        private void End()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 0) OnEnded?.Invoke();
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
            _capturing = false;
            _stopping.Set();
            End();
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
            _stopping.Set();
            // Disposed from inside an OnFrame handler (OnFrame is raised on the capture thread; an awaiter's
            // continuation runs inline there): joining our own thread only times out, and releasing the
            // duplication / D3D objects here pulls them out from under the capture loop still on this stack. Same bug as
            // WindowsVideoTrack (Internal CLR error 0x80131506, 2026-09-23). The loop releases them on exit, and so it does
            // when it does not end within the two seconds.
            if (_captureThread == null) ReleaseDesktop();
            else if (Thread.CurrentThread != _captureThread) { _captureThread.Join(2000); End(); }
        }

        /// <summary>
        /// Releases the native capture objects. Idempotent (each field is nulled). Only for the capture thread, and for
        /// <see cref="Dispose"/> when there is none.
        /// </summary>
        private void ReleaseDesktop()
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
        }
    }
}
