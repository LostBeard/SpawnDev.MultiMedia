using SpawnDev.MultiMedia;
using SpawnDev.MultiMedia.Windows;
using SpawnDev.UnitTesting;

namespace SpawnDev.MultiMedia.Demo.Shared.UnitTests
{
    /// <summary>Windows takes the desktop away when the screen is locked, a prompt asks for an administrator, or the display mode changes. Until 2.7.1 the capture was over then.</summary>
    public abstract partial class MultiMediaTestBase
    {
        [TestMethod]
        public async Task ScreenCapture_GoesOn_WhenTheDesktopComesBack()
        {
            if (OperatingSystem.IsBrowser()) return;
            IMediaStream stream;
            try { stream = await MediaDevices.GetDisplayMedia(new MediaStreamConstraints { Video = true }); }
            catch (MediaDeviceException ex) when (ex.InnerException is InvalidOperationException) { throw new UnsupportedTestException(ex.Message); }
            using var _ = stream;
            var track = (WindowsDisplayTrack)stream.GetVideoTracks()[0];
            int pictures = 0, muted = 0, unmuted = 0, ended = 0; VideoFrame? last = null; bool away = false;
            track.OnFrame += f => { last = f; Interlocked.Increment(ref pictures); }; track.OnMute += () => Interlocked.Increment(ref muted); track.OnUnmute += () => Interlocked.Increment(ref unmuted); track.OnEnded += () => Interlocked.Increment(ref ended);
            await Until(() => pictures > 0, "the first picture");
            track.DesktopAway = () => Volatile.Read(ref away);

            for (int round = 1; round <= 3; round++)
            {
                Volatile.Write(ref away, true);
                await Until(() => muted == round, $"round {round}: OnMute");
                int before = pictures; await Task.Delay(400);
                if (!track.Muted || track.ReadyState != "live") throw new Exception($"round {round}, the desktop is away: muted {track.Muted}, {track.ReadyState}");
                if (pictures != before) throw new Exception($"round {round}: {pictures - before} pictures of a desktop that is away");
                last = null; Volatile.Write(ref away, false);
                // also when nothing moves on it: somebody who shows it needs the picture it has now
                await Until(() => pictures > before, $"round {round}: a picture after the desktop came back");
                if (track.Muted || unmuted != round || muted != round) throw new Exception($"round {round}, the desktop is back: muted {track.Muted}, OnMute {muted}, OnUnmute {unmuted}");
                if (last!.Width != track.Width || last.Data.Length != track.Width * track.Height * 4 || last.Data.Span.IndexOfAnyExcept((byte)0) < 0) throw new Exception($"round {round}: the picture is {last.Width}x{last.Height}, {last.Data.Length} bytes");
            }

            // Closed while the desktop is away: at once, and not after the wait for the next try
            Volatile.Write(ref away, true); await Until(() => muted == 4, "OnMute before the end"); await Task.Delay(700);
            var t = System.Diagnostics.Stopwatch.StartNew(); track.Dispose();
            if (t.ElapsedMilliseconds > 250 || track.ReadyState != "ended" || ended != 1) throw new Exception($"Dispose took {t.ElapsedMilliseconds} ms, {track.ReadyState}, OnEnded {ended} times");

            static async Task Until(Func<bool> what, string name) { for (int i = 0; i < 500; i++) { if (what()) return; await Task.Delay(10); } throw new Exception($"{name}: not within 5 s"); }
        }
    }
}
