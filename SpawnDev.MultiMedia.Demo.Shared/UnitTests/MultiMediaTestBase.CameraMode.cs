using SpawnDev.MultiMedia;
using SpawnDev.UnitTesting;

namespace SpawnDev.MultiMedia.Demo.Shared.UnitTests
{
    /// <summary>Which of a camera's modes a wish gets. Until 2.6.3 the size and rate that were asked for were never looked at.</summary>
    public abstract partial class MultiMediaTestBase
    {
        [TestMethod]
        public async Task CameraMode_Nearest_IsWhatWasAskedFor()
        {
            // a usual webcam: small and plain at 30 a second, large and plain only at 5, large at 30 as MJPG
            CameraMode[] webcam = [new(640, 480, 30, VideoPixelFormat.YUY2), new(1920, 1080, 5, VideoPixelFormat.YUY2), new(1280, 720, 10, VideoPixelFormat.YUY2), new(640, 480, 30, VideoPixelFormat.MJPG), new(1280, 720, 30, VideoPixelFormat.MJPG), new(1920, 1080, 30, VideoPixelFormat.MJPG), new(0, 0, 30, null)];
            foreach (var (wish, want) in new (MediaTrackConstraints, int)[]
            {
                (new() { Width = 640, Height = 480 }, 0), (new() { Width = 640, Height = 480, PixelFormat = VideoPixelFormat.MJPG }, 3), (new() { Width = 1280, Height = 720 }, 4), (new() { Width = 1920, Height = 1080 }, 5),
                (new() { Width = 1920, Height = 1080, FrameRate = 5 }, 1), (new() { Width = 1280, Height = 720, FrameRate = 10 }, 2), (new() { Width = 3840, Height = 2160 }, 5), (new() { Width = 320, Height = 240 }, 0), (new() { Height = 720 }, 4), (new(), 0),
            })
            {
                int got = CameraMode.Nearest(webcam, wish);
                if (got != want) throw new Exception($"{wish.Width}x{wish.Height} at {wish.FrameRate} {wish.PixelFormat}: mode {got} ({(got < 0 ? "none" : webcam[got])}), not {want} ({webcam[want]})");
            }
            if (CameraMode.Nearest([], new() { Width = 640 }) != -1) throw new Exception("a camera without modes");
            await Task.CompletedTask;
        }
    }
}
