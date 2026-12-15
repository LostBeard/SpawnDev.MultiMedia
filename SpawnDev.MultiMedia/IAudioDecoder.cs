namespace SpawnDev.MultiMedia
{
    /// <summary>
    /// Platform audio decoder: compressed packets in (for AAC: raw access units, as an MP4 sample or a Matroska block holds them, no ADTS
    /// header), interleaved float PCM out.
    ///
    /// Implementations:
    /// - <see cref="SpawnDev.MultiMedia.Windows.WindowsAacDecoder"/> (Windows: the Media Foundation AAC decoder MFT)
    /// - <see cref="SpawnDev.MultiMedia.Browser.BrowserAudioDecoder"/> (browser: WebCodecs <c>AudioDecoder</c>)
    /// </summary>
    /// <remarks>
    /// Decoders return every sample they decode, the encoder's priming included (AAC: usually the first 1024 or 2112 samples). Dropping it,
    /// as a container's edit list says, is the caller's job: see <see cref="AudioDecoderFactory.DecodeAllAsync"/>.
    /// </remarks>
    public interface IAudioDecoder : IDisposable
    {
        /// <summary>Codec identifier, e.g. <c>"aac"</c>.</summary>
        string Codec { get; }

        /// <summary>Output sample rate (samples per second per channel).</summary>
        int SampleRate { get; }

        /// <summary>Output channel count.</summary>
        int Channels { get; }

        /// <summary>Feeds one packet. Returns the interleaved samples that are ready (none, one packet's or more: browsers decode asynchronously).</summary>
        /// <param name="packet">The encoded bytes of one access unit.</param>
        /// <param name="timestamp100ns">Presentation time in 100-nanosecond units.</param>
        Task<float[]> DecodeAsync(ReadOnlyMemory<byte> packet, long timestamp100ns);

        /// <summary>Ends the stream: returns every sample still inside the decoder.</summary>
        Task<float[]> FlushAsync();
    }

    /// <summary>Factory for platform audio decoders.</summary>
    public static class AudioDecoderFactory
    {
        /// <summary>
        /// An AAC decoder for a stream described by its AudioSpecificConfig (an MP4 <c>esds</c> DecoderSpecificInfo, or Matroska's
        /// CodecPrivate for A_AAC). Windows: Media Foundation. Browser: WebCodecs. Elsewhere: <see cref="PlatformNotSupportedException"/>.
        /// </summary>
        /// <param name="audioSpecificConfig">The AudioSpecificConfig bytes (ISO/IEC 14496-3 1.6.2.1), e.g. <c>12 10</c> for AAC-LC 44.1 kHz stereo.</param>
        /// <param name="sampleRate">The container's sample rate.</param>
        /// <param name="channels">The container's channel count.</param>
        public static async Task<IAudioDecoder> CreateAacAsync(byte[] audioSpecificConfig, int sampleRate, int channels)
        {
            ArgumentNullException.ThrowIfNull(audioSpecificConfig);
            if (audioSpecificConfig.Length < 2) throw new ArgumentException("an AudioSpecificConfig is at least 2 bytes", nameof(audioSpecificConfig));
            if (OperatingSystem.IsBrowser())
                return await Browser.BrowserAudioDecoder.CreateAsync(AacCodecString(audioSpecificConfig), audioSpecificConfig, sampleRate, channels);
            if (OperatingSystem.IsWindows())
                return new Windows.WindowsAacDecoder(audioSpecificConfig, sampleRate, channels);
            throw new PlatformNotSupportedException("AAC decoding is available on Windows and in the browser");
        }

        /// <summary>The WebCodecs / RFC 6381 codec string of an AAC stream: <c>mp4a.40.</c> + the audio object type (2 = AAC-LC, 5 = HE-AAC, 29 = HE-AAC v2).</summary>
        public static string AacCodecString(byte[] audioSpecificConfig)
        {
            var aot = audioSpecificConfig[0] >> 3;
            if (aot == 31) aot = 32 + (((audioSpecificConfig[0] & 7) << 3) | (audioSpecificConfig[1] >> 5));
            return "mp4a.40." + aot;
        }

        /// <summary>
        /// Decodes a whole track and drops the first <paramref name="skipSamples"/> samples per channel (the encoder priming an MP4 edit list
        /// or Matroska CodecDelay names), keeping the end as decoded. That is what ffmpeg, and so ComfyUI's LoadVideo, returns for AAC in MP4.
        /// </summary>
        /// <returns>Interleaved samples.</returns>
        public static async Task<float[]> DecodeAllAsync(IAudioDecoder decoder, IEnumerable<(ReadOnlyMemory<byte> Data, long Timestamp100ns)> packets, int skipSamples = 0)
        {
            var parts = new List<float[]>();
            foreach (var (data, ts) in packets) parts.Add(await decoder.DecodeAsync(data, ts));
            parts.Add(await decoder.FlushAsync());
            var skip = Math.Max(0, skipSamples) * decoder.Channels;
            var total = 0L;
            foreach (var p in parts) total += p.Length;
            var result = new float[Math.Max(0, total - skip)];
            var at = 0;
            foreach (var p in parts)
            {
                var from = Math.Min(p.Length, skip);
                skip -= from;
                Array.Copy(p, from, result, at, p.Length - from);
                at += p.Length - from;
            }
            return result;
        }
    }
}
