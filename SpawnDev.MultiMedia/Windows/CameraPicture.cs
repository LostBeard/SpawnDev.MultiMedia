namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>From the memory a camera's picture lies in to the bytes <see cref="VideoFrame.Data"/> promises: rows without padding, the first row first, and RGB24 as red, green, blue.</summary>
    internal static class CameraPicture
    {
        /// <param name="stride">Bytes from one row to the next; negative when the last row of the picture comes first, as Windows stores RGB pictures often; 0 when the rows have no padding.</param>
        public static byte[] Pack(ReadOnlySpan<byte> from, int width, int height, VideoPixelFormat format, int stride)
        {
            int row = format switch { VideoPixelFormat.NV12 or VideoPixelFormat.I420 => width, VideoPixelFormat.YUY2 or VideoPixelFormat.UYVY => width * 2, VideoPixelFormat.RGB24 => width * 3, VideoPixelFormat.BGRA or VideoPixelFormat.RGBA => width * 4, _ => 0 };
            if (row == 0) return from.ToArray();      // MJPG is a file of any length
            bool planar = format is VideoPixelFormat.NV12 or VideoPixelFormat.I420, upsideDown = stride < 0 && !planar; int size = planar ? width * height * 3 / 2 : row * height;
            if (from.Length < size) return from.ToArray();      // less than a picture: the caller sees it by its length
            int pitch = Math.Max(row, Math.Abs(stride)); var data = new byte[size];
            // a buffer of exactly a picture has no padding, whatever the type says; more rows than there are bytes for cannot be padded either
            if (from.Length == size || (long)pitch * (planar ? height * 3 / 2 : height) > from.Length) pitch = row;
            for (int y = 0; y < height; y++) from.Slice((upsideDown ? height - 1 - y : y) * pitch, row).CopyTo(data.AsSpan(y * row));
            if (planar)
            {
                // the colour begins after ALL rows of the surface, which can be more than the picture has
                int surfaceRows = pitch == row && from.Length == size ? height : Math.Max(height, from.Length * 2 / (3 * pitch)), at = surfaceRows * pitch;
                if (format == VideoPixelFormat.NV12) for (int y = 0; y < height / 2; y++) from.Slice(at + y * pitch, row).CopyTo(data.AsSpan((height + y) * row));
                else for (int plane = 0; plane < 2; plane++) for (int y = 0; y < height / 2; y++) from.Slice(at + plane * (surfaceRows / 2) * (pitch / 2) + y * (pitch / 2), row / 2).CopyTo(data.AsSpan(width * height + (plane * (height / 2) + y) * (row / 2)));
            }
            // Windows' RGB24 is blue, green, red in memory
            if (format == VideoPixelFormat.RGB24) for (int i = 0; i + 2 < data.Length; i += 3) (data[i], data[i + 2]) = (data[i + 2], data[i]);
            return data;
        }
    }
}
