using SpawnDev.SpawnJS;
using SpawnDev.SpawnJS.JSObjects;

namespace SpawnDev.MultiMedia.Browser
{
    /// <summary>
    /// Audio decoder on the browser's WebCodecs <c>AudioDecoder</c>. Output arrives asynchronously: <see cref="DecodeAsync"/> returns what has
    /// been decoded so far and <see cref="FlushAsync"/> the rest, interleaved float either way.
    /// </summary>
    public sealed class BrowserAudioDecoder : IAudioDecoder
    {
        private readonly AudioDecoder _decoder;
        private readonly ActionCallback<AudioData> _output;
        private readonly ActionCallback<DOMException> _error;
        private readonly List<Task<float[]>> _pending = new();
        private string? _failure;
        private bool _disposed;

        /// <inheritdoc/>
        public string Codec { get; }
        /// <inheritdoc/>
        public int SampleRate { get; }
        /// <inheritdoc/>
        public int Channels { get; }

        private BrowserAudioDecoder(string codec, int sampleRate, int channels, AudioDecoderConfig config)
        {
            Codec = codec.StartsWith("mp4a.", StringComparison.Ordinal) ? "aac" : codec;
            SampleRate = sampleRate;
            Channels = channels;
            _output = new ActionCallback<AudioData>(data => _pending.Add(ReadAsync(data)));
            _error = new ActionCallback<DOMException>(e => { _failure = $"{e.Name}: {e.Message}"; e.Dispose(); });
            _decoder = new AudioDecoder(new AudioDecoderInit { Output = _output, Error = _error });
            _decoder.Configure(config);
        }

        /// <summary>A decoder for <paramref name="codec"/> (a WebCodecs codec string such as <c>mp4a.40.2</c>), or <see cref="NotSupportedException"/> if the browser has none.</summary>
        public static async Task<BrowserAudioDecoder> CreateAsync(string codec, byte[]? description, int sampleRate, int channels)
        {
            var config = new AudioDecoderConfig { Codec = codec, SampleRate = sampleRate, NumberOfChannels = channels };
            if (description != null) config.Description = description;
            var support = await AudioDecoder.IsConfigSupported(config);
            if (!support.Supported) throw new NotSupportedException($"this browser's WebCodecs AudioDecoder does not decode {codec} ({sampleRate} Hz, {channels} ch)");
            return new BrowserAudioDecoder(codec, sampleRate, channels, config);
        }

        private static async Task<float[]> ReadAsync(AudioData data)
        {
            try
            {
                var frames = (int)data.NumberOfFrames;
                var channels = (int)data.NumberOfChannels;
                var format = data.Format;
                var result = new float[frames * channels];
                if (format == "f32")
                {
                    using var dst = new Float32Array(frames * channels);
                    await data.CopyTo(dst, new AudioDataCopyToOptions { PlaneIndex = 0 });
                    dst.ToArray(0, frames * channels).CopyTo(result, 0);
                }
                else if (format == "f32-planar")
                {
                    using var plane = new Float32Array(frames);
                    for (var c = 0; c < channels; c++)
                    {
                        await data.CopyTo(plane, new AudioDataCopyToOptions { PlaneIndex = c });
                        var tmp = plane.ToArray(0, frames);
                        for (var i = 0; i < frames; i++) result[i * channels + c] = tmp[i];
                    }
                }
                else throw new NotSupportedException($"AudioData format {format} (expected f32 or f32-planar)");
                return result;
            }
            finally
            {
                data.Close();
                data.Dispose();
            }
        }

        private async Task<float[]> TakeReadyAsync(bool all)
        {
            var parts = new List<float[]>();
            while (_pending.Count > 0 && (all || _pending[0].IsCompleted))
            {
                parts.Add(await _pending[0]);
                _pending.RemoveAt(0);
            }
            if (_failure != null) throw new InvalidOperationException("AudioDecoder failed: " + _failure);
            var result = new float[parts.Sum(p => p.Length)];
            var at = 0;
            foreach (var p in parts) { p.CopyTo(result, at); at += p.Length; }
            return result;
        }

        /// <inheritdoc/>
        public async Task<float[]> DecodeAsync(ReadOnlyMemory<byte> packet, long timestamp100ns)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_failure != null) throw new InvalidOperationException("AudioDecoder failed: " + _failure);
            if (!packet.IsEmpty)
            {
                using var buffer = new ArrayBuffer(packet.Length);
                using (var view = new Uint8Array(buffer)) view.Set(packet.ToArray());
                using var chunk = new EncodedAudioChunk(new EncodedAudioChunkInit { Type = EncodedAudioChunkType.Key, Timestamp = timestamp100ns / 10, Data = buffer });
                _decoder.Decode(chunk);
            }
            return await TakeReadyAsync(false);
        }

        /// <inheritdoc/>
        public async Task<float[]> FlushAsync()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await _decoder.Flush();
            return await TakeReadyAsync(true);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { if (_decoder.State != "closed") _decoder.Close(); } catch { /* best-effort teardown */ }
            _decoder.Dispose();
            _output.Dispose();
            _error.Dispose();
        }
    }
}
