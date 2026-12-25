using SpawnDev.MultiMedia;
using SpawnDev.MultiMedia.Windows;
using SpawnDev.UnitTesting;

namespace SpawnDev.MultiMedia.Demo.Shared.UnitTests
{
    /// <summary>A camera's picture as it lies in Windows' memory, and as a frame has to have it: no padding, first row first, RGB24 as red, green, blue.</summary>
    public abstract partial class MultiMediaTestBase
    {
        [TestMethod]
        public async Task CameraPicture_Pack_PutsRowsAndColoursInPlace()
        {
            const int w = 6, h = 4;
            // every byte of a packed picture has a value of its own; the surface has them where Windows puts them, and 255 everywhere else
            foreach (var (format, bytes) in new[] { (VideoPixelFormat.RGB24, 3), (VideoPixelFormat.BGRA, 4), (VideoPixelFormat.YUY2, 2), (VideoPixelFormat.UYVY, 2) })
                foreach (int padding in new[] { 0, 2, 10 })
                    foreach (bool lastRowFirst in new[] { false, true })
                        foreach (int rowsBelow in new[] { 0, 2 })
                        {
                            int row = w * bytes, pitch = row + padding; var want = new byte[row * h]; for (int i = 0; i < want.Length; i++) want[i] = (byte)i;
                            var surface = new byte[pitch * (h + rowsBelow)]; Array.Fill(surface, (byte)255);
                            for (int y = 0; y < h; y++)
                                for (int x = 0; x < row; x++) surface[(lastRowFirst ? h - 1 - y : y) * pitch + (format == VideoPixelFormat.RGB24 ? x / 3 * 3 + (2 - x % 3) : x)] = want[y * row + x];
                            Same($"{format}, {padding} bytes of padding, {(lastRowFirst ? "last" : "first")} row first, {rowsBelow} rows below", CameraPicture.Pack(surface, w, h, format, lastRowFirst ? -pitch : pitch), want);
                        }
            foreach (var format in new[] { VideoPixelFormat.NV12, VideoPixelFormat.I420 })
                foreach (var (padding, rowsBelow) in new[] { (0, 0), (2, 0), (0, 4), (10, 4) })
                {
                    int pitch = w + padding, rows = h + rowsBelow; var want = new byte[w * h * 3 / 2]; for (int i = 0; i < want.Length; i++) want[i] = (byte)i;
                    var surface = new byte[pitch * rows * 3 / 2]; Array.Fill(surface, (byte)255);
                    for (int y = 0; y < h; y++) Array.Copy(want, y * w, surface, y * pitch, w);
                    if (format == VideoPixelFormat.NV12) for (int y = 0; y < h / 2; y++) Array.Copy(want, (h + y) * w, surface, (rows + y) * pitch, w);
                    else for (int p = 0; p < 2; p++) for (int y = 0; y < h / 2; y++) Array.Copy(want, w * h + (p * h / 2 + y) * w / 2, surface, rows * pitch + (p * rows / 2 + y) * pitch / 2, w / 2);
                    Same($"{format}, {padding} bytes of padding, {rowsBelow} rows below", CameraPicture.Pack(surface, w, h, format, pitch), want);
                }
            byte[] file = [0xFF, 0xD8, 1, 2, 3]; Same("MJPG", CameraPicture.Pack(file, 640, 480, VideoPixelFormat.MJPG, 0), file); Same("less than a picture", CameraPicture.Pack(file, w, h, VideoPixelFormat.BGRA, 24), file);
            await Task.CompletedTask;

            static void Same(string what, byte[] got, byte[] want) { if (!got.AsSpan().SequenceEqual(want)) throw new Exception($"{what}: {Convert.ToHexString(got.AsSpan(0, Math.Min(24, got.Length)))}... ({got.Length} bytes), not {Convert.ToHexString(want.AsSpan(0, Math.Min(24, want.Length)))}... ({want.Length})"); }
        }
    }
}
