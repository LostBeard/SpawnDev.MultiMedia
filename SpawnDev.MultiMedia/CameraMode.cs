namespace SpawnDev.MultiMedia
{
    /// <summary>One of the sizes, rates and formats a camera offers. <paramref name="Format"/> is null when this library has no name for it.</summary>
    public readonly record struct CameraMode(int Width, int Height, double FrameRate, VideoPixelFormat? Format)
    {
        /// <summary>
        /// The index of the mode that is nearest to <paramref name="wish"/>, as a browser does it with "ideal" values: how far off each of width, height and rate is, in parts of the larger one. What the wish does not name counts little: a rate
        /// near 30 is better than 5 a second, and pictures that need no unpacking are better than MJPG, in this order. A wish no mode fulfils is no error, the track's settings say what it became. -1 when there is no mode.
        /// </summary>
        public static int Nearest(IReadOnlyList<CameraMode> modes, MediaTrackConstraints wish)
        {
            static double Off(double have, double want) => Math.Abs(have - want) / Math.Max(1, Math.Max(have, want));
            int best = -1; var least = double.MaxValue;
            for (int i = 0; i < modes.Count; i++)
            {
                var (width, height, rate, format) = modes[i]; if (width <= 0 || height <= 0) continue;
                var off = (wish.Width is int w ? Off(width, w) : 0) + (wish.Height is int h ? Off(height, h) : 0) + (wish.FrameRate is double f ? Off(rate, f) : 0.01 * Off(rate, 30))
                    + (format == null ? 0.004 : format == wish.PixelFormat ? 0 : format == VideoPixelFormat.MJPG ? 0.002 : 0.001);
                if (off < least) (least, best) = (off, i);
            }
            return best;
        }
    }
}
