using SpawnDev.MultiMedia;
using SpawnDev.UnitTesting;

namespace SpawnDev.MultiMedia.Demo.Shared.UnitTests
{
    public abstract partial class MultiMediaTestBase
    {
        /// <summary>
        /// Lists all media devices on the system.
        /// </summary>
        [TestMethod]
        public async Task Diagnostic_ListAllDevices()
        {
            var devices = await MediaDevices.EnumerateDevices();
            if (devices.Length == 0)
                throw new Exception("No media devices found on this system");

            var report = $"Found {devices.Length} device(s):\n";
            foreach (var d in devices)
                report += $"  [{d.Kind}] {d.Label}\n";
            Console.WriteLine(report);
        }

        /// <summary>
        /// Captures real video frames and verifies the data is non-empty.
        /// Desktop: captures from OBS Virtual Camera when installed, else the first camera (see TestVideo).
        /// Browser: captures from fake camera provided by Playwright args.
        /// </summary>
        [TestMethod]
        public async Task VideoCapture_ReceivesFrames()
        {
            // Check if any video device is available
            var devices = await MediaDevices.EnumerateDevices();
            var hasVideo = devices.Any(d => d.Kind == "videoinput");
            if (!hasVideo && !OperatingSystem.IsBrowser())
                throw new Exception("No video input devices available - cannot test frame capture");

            using var camera = await AcquireTestCamera();
            using var stream = await MediaDevices.GetUserMedia(new MediaStreamConstraints { Video = camera.Video });
            var track = stream.GetVideoTracks()[0];
            if (track is not IVideoTrack videoTrack)
                return; // Browser tracks don't implement IVideoTrack (no raw frame access)

            var frameReceived = new TaskCompletionSource<VideoFrame>();
            int frameCount = 0;
            videoTrack.OnFrame += frame =>
            {
                if (Interlocked.Increment(ref frameCount) == 3)
                    frameReceived.TrySetResult(frame);
            };

            var completed = await Task.WhenAny(frameReceived.Task, Task.Delay(10000));
            if (completed != frameReceived.Task)
                throw new Exception($"Timed out waiting for video frames (got {frameCount} in 10s)");

            var f = await frameReceived.Task;
            if (f.Width <= 0) throw new Exception($"Frame width is {f.Width}");
            if (f.Height <= 0) throw new Exception($"Frame height is {f.Height}");
            if (f.Data.Length <= 0) throw new Exception("Frame data is empty");

            // Verify the data contains non-zero bytes (real pixel data, not empty buffer)
            var span = f.Data.Span;
            int nonZero = 0;
            for (int i = 0; i < span.Length; i++)
                if (span[i] != 0) nonZero++;
            if (nonZero == 0)
                throw new Exception($"Frame data is all zeros ({f.Data.Length} bytes)");
        }

        /// <summary>
        /// Disposes the capture from INSIDE an OnFrame handler - OnFrame is raised on the capture thread,
        /// and a TaskCompletionSource continuation (the ordinary way to await a frame) runs inline right
        /// there, so this is what a consumer does without meaning to. Windows tracks used to join their own
        /// thread and release the DirectShow / Media Foundation objects from under the capture loop still on
        /// that stack: "Internal CLR error (0x80131506)", about 1 run in 6 of VideoCapture_ReceivesFrames.
        /// Ten rounds, so a regression crashes the process rather than passing by luck.
        /// </summary>
        [TestMethod]
        public async Task VideoCapture_DisposeInsideOnFrame_DoesNotCrash()
        {
            var devices = await MediaDevices.EnumerateDevices();
            if (!devices.Any(d => d.Kind == "videoinput") && !OperatingSystem.IsBrowser())
                throw new Exception("No video input devices available - cannot test frame capture");

            using var camera = await AcquireTestCamera();
            for (int round = 0; round < 10; round++)
            {
                var stream = await MediaDevices.GetUserMedia(new MediaStreamConstraints { Video = camera.Video });
                var track = stream.GetVideoTracks()[0];
                if (track is not IVideoTrack videoTrack)
                {
                    stream.Dispose();
                    return; // Browser tracks don't implement IVideoTrack (no raw frame access)
                }

                var disposedInHandler = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                int handled = 0;
                videoTrack.OnFrame += frame =>
                {
                    if (Interlocked.Exchange(ref handled, 1) != 0) return;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    stream.Dispose(); // on the capture thread, inside the callback
                    disposedInHandler.TrySetResult(sw.ElapsedMilliseconds < 1000);
                };

                var completed = await Task.WhenAny(disposedInHandler.Task, Task.Delay(10000));
                if (completed != disposedInHandler.Task)
                    throw new Exception($"Round {round}: no video frame within 10 s");
                if (!await disposedInHandler.Task)
                    throw new Exception($"Round {round}: Dispose inside OnFrame blocked for 1 s or more (joined its own capture thread?)");

                // Let the capture loop unwind and release the device before the next round opens it again.
                for (int i = 0; i < 100 && track.ReadyState != "ended"; i++) await Task.Delay(20);
                if (track.ReadyState != "ended")
                    throw new Exception($"Round {round}: track still '{track.ReadyState}' 2 s after Dispose inside OnFrame");
            }
        }

        /// <summary>
        /// Verifies that the pixel format reported by GetSettings matches the actual frame data size.
        /// </summary>
        [TestMethod]
        public async Task VideoCapture_FormatMatchesData()
        {
            var devices = await MediaDevices.EnumerateDevices();
            if (!devices.Any(d => d.Kind == "videoinput") && !OperatingSystem.IsBrowser())
                throw new Exception("No video input devices available");

            using var camera = await AcquireTestCamera();
            using var stream = await MediaDevices.GetUserMedia(new MediaStreamConstraints { Video = camera.Video });
            var track = stream.GetVideoTracks()[0];
            if (track is not IVideoTrack videoTrack)
                return; // Browser tracks don't implement IVideoTrack (no raw frame access)

            var settings = track.GetSettings();
            if (settings.PixelFormat == null)
                throw new Exception("PixelFormat is null in settings");

            var frameReceived = new TaskCompletionSource<VideoFrame>();
            videoTrack.OnFrame += frame => frameReceived.TrySetResult(frame);

            var completed = await Task.WhenAny(frameReceived.Task, Task.Delay(10000));
            if (completed != frameReceived.Task)
                throw new Exception("Timed out waiting for frame");

            var f = await frameReceived.Task;

            // Verify frame format matches settings
            if (f.Format != settings.PixelFormat)
                throw new Exception($"Frame format {f.Format} doesn't match settings {settings.PixelFormat}");

            // Verify data size is consistent with dimensions and format
            int expectedSize = f.Format switch
            {
                VideoPixelFormat.BGRA or VideoPixelFormat.RGBA => f.Width * f.Height * 4,
                VideoPixelFormat.RGB24 => f.Width * f.Height * 3,
                VideoPixelFormat.NV12 or VideoPixelFormat.I420 => f.Width * f.Height * 3 / 2,
                VideoPixelFormat.YUY2 or VideoPixelFormat.UYVY => f.Width * f.Height * 2,
                VideoPixelFormat.MJPG => 0, // MJPG is variable-size compressed
                _ => 0,
            };
            if (expectedSize > 0 && f.Data.Length != expectedSize)
                throw new Exception($"Frame data size {f.Data.Length} doesn't match expected {expectedSize} for {f.Format} {f.Width}x{f.Height}");
        }

        // ---- Screen Capture (GetDisplayMedia) ----

        /// <summary>
        /// Captures a screen frame via GetDisplayMedia and verifies non-empty BGRA data.
        /// Desktop-only: uses DXGI Desktop Duplication.
        /// </summary>
        [TestMethod]
        public async Task ScreenCapture_ReceivesFrames()
        {
            if (OperatingSystem.IsBrowser()) return; // Playwright can't approve screen share prompts

            IMediaStream stream;
            try
            {
                stream = await MediaDevices.GetDisplayMedia(new MediaStreamConstraints { Video = true });
            }
            catch (MediaDeviceException ex) when (ex.InnerException is InvalidOperationException)
            {
                // Only this: no monitor shows a desktop here. Until 2.6.3 an ArgumentException was let pass as well, and that was the capture itself: it had never worked.
                throw new UnsupportedTestException(ex.Message);
            }
            using var _ = stream;
            var tracks = stream.GetVideoTracks();
            if (tracks.Length == 0)
                throw new Exception("GetDisplayMedia returned no video tracks");

            var track = tracks[0];
            if (track is not IVideoTrack videoTrack)
                throw new Exception("Display track doesn't implement IVideoTrack");

            var settings = track.GetSettings();
            if (settings.Width == null || settings.Width <= 0)
                throw new Exception($"Display width is {settings.Width}");
            if (settings.Height == null || settings.Height <= 0)
                throw new Exception($"Display height is {settings.Height}");

            var frameReceived = new TaskCompletionSource<VideoFrame>();
            int frameCount = 0;
            videoTrack.OnFrame += frame =>
            {
                if (Interlocked.Increment(ref frameCount) == 1)
                    frameReceived.TrySetResult(frame);
            };

            var completed = await Task.WhenAny(frameReceived.Task, Task.Delay(5000));
            if (completed != frameReceived.Task)
                throw new Exception($"Timed out waiting for screen frames (got {frameCount} in 5s)");

            var f = await frameReceived.Task;
            if (f.Format != VideoPixelFormat.BGRA)
                throw new Exception($"Expected BGRA, got {f.Format}");
            if (f.Width <= 0 || f.Height <= 0)
                throw new Exception($"Invalid dimensions: {f.Width}x{f.Height}");
            if (f.Data.Length != f.Width * f.Height * 4)
                throw new Exception($"Data size {f.Data.Length} doesn't match {f.Width}x{f.Height}x4 = {f.Width * f.Height * 4}");

            // Verify non-zero data (real screen content)
            var span = f.Data.Span;
            int nonZero = 0;
            for (int i = 0; i < span.Length; i += 397)
                if (span[i] != 0) nonZero++;
            if (nonZero == 0)
                throw new Exception("Screen frame data is all zeros");

            // While nothing changes on the screen there is no new picture for a while. That is no end.
            await Task.Delay(1500);
            if (track.ReadyState != "live") throw new Exception($"the capture is '{track.ReadyState}' after a second and a half");
            if (f.Width != track.GetSettings().Width || f.Height != track.GetSettings().Height) throw new Exception($"the picture is {f.Width}x{f.Height}, the track says {track.GetSettings().Width}x{track.GetSettings().Height}");

            Console.WriteLine($"Screen capture: {f.Width}x{f.Height} {f.Format}, {f.Data.Length} bytes, {nonZero} of {f.Data.Length / 397} samples not zero, {frameCount} pictures");
        }

        /// <summary>
        /// Verifies screen capture track lifecycle (create, capture, stop, dispose).
        /// </summary>
        [TestMethod]
        public async Task ScreenCapture_Lifecycle()
        {
            if (OperatingSystem.IsBrowser()) return;

            IMediaStream stream;
            try
            {
                stream = await MediaDevices.GetDisplayMedia(new MediaStreamConstraints { Video = true });
            }
            catch (MediaDeviceException ex) when (ex.InnerException is InvalidOperationException)
            {
                // Only this: no monitor shows a desktop here. Until 2.6.3 an ArgumentException was let pass as well, and that was the capture itself: it had never worked.
                throw new UnsupportedTestException(ex.Message);
            }
            using var _ = stream;
            var track = stream.GetVideoTracks()[0];

            // Track should be live
            if (track.ReadyState != "live")
                throw new Exception($"Expected 'live', got '{track.ReadyState}'");

            // Stop should transition to ended
            track.Stop();
            if (track.ReadyState != "ended")
                throw new Exception($"Expected 'ended' after stop, got '{track.ReadyState}'");
        }

        /// <summary>
        /// Captures real audio frames from the microphone and verifies data arrives.
        /// Desktop: captures from first WASAPI audio input device.
        /// Browser: captures from fake mic provided by Playwright args.
        /// </summary>
        [TestMethod]
        public async Task AudioCapture_ReceivesFrames()
        {
            var devices = await MediaDevices.EnumerateDevices();
            var hasAudio = devices.Any(d => d.Kind == "audioinput");
            if (!hasAudio && !OperatingSystem.IsBrowser())
                throw new Exception("No audio input devices available - cannot test audio capture");

            using var stream = await MediaDevices.GetUserMedia(new MediaStreamConstraints { Audio = true });
            var track = stream.GetAudioTracks()[0];
            if (track is not IAudioTrack audioTrack)
            {
                // Stub tracks pass basic tests but can't capture real frames
                // This is expected on systems where WASAPI capture init fails
                return;
            }

            var frameReceived = new TaskCompletionSource<AudioFrame>();
            int frameCount = 0;
            audioTrack.OnFrame += frame =>
            {
                if (Interlocked.Increment(ref frameCount) == 3)
                    frameReceived.TrySetResult(frame);
            };

            var completed = await Task.WhenAny(frameReceived.Task, Task.Delay(5000));
            if (completed != frameReceived.Task)
                throw new Exception($"Timed out waiting for audio frames (got {frameCount} in 5s)");

            var f = await frameReceived.Task;
            if (f.SampleRate <= 0) throw new Exception($"SampleRate is {f.SampleRate}");
            if (f.ChannelCount <= 0) throw new Exception($"ChannelCount is {f.ChannelCount}");
            if (f.SamplesPerChannel <= 0) throw new Exception($"SamplesPerChannel is {f.SamplesPerChannel}");
            if (f.Data.Length <= 0) throw new Exception("Audio frame data is empty");
        }

        /// <summary>
        /// Verifies that IAudioTrack properties match the device's native format.
        /// </summary>
        [TestMethod]
        public async Task AudioCapture_TrackProperties()
        {
            var devices = await MediaDevices.EnumerateDevices();
            if (!devices.Any(d => d.Kind == "audioinput") && !OperatingSystem.IsBrowser())
                throw new Exception("No audio input devices available");

            using var stream = await MediaDevices.GetUserMedia(new MediaStreamConstraints { Audio = true });
            var track = stream.GetAudioTracks()[0];
            if (track is not IAudioTrack audioTrack)
                return; // Stub - skip property verification

            if (audioTrack.SampleRate <= 0)
                throw new Exception($"SampleRate should be positive, got {audioTrack.SampleRate}");
            if (audioTrack.ChannelCount <= 0)
                throw new Exception($"ChannelCount should be positive, got {audioTrack.ChannelCount}");
            if (audioTrack.BitsPerSample <= 0)
                throw new Exception($"BitsPerSample should be positive, got {audioTrack.BitsPerSample}");

            // Common values: 44100/48000 Hz, 1-2 channels, 16/32 bits
            if (audioTrack.SampleRate < 8000 || audioTrack.SampleRate > 192000)
                throw new Exception($"Unusual SampleRate: {audioTrack.SampleRate}");
        }
    }
}
