using SpawnDev.UnitTesting;
using System.IO.Compression;
using System.Text.Json;

namespace SpawnDev.MultiMedia.Demo.Shared.UnitTests
{
    /// <summary>
    /// The AAC decoder (<see cref="AudioDecoderFactory.CreateAacAsync"/>: Media Foundation on Windows, WebCodecs in the browser) against
    /// ffmpeg's decode of the same packets, which is what ComfyUI's LoadVideo returns for the AAC track of a SaveVideo MP4 (TestData/README.md).
    /// </summary>
    public abstract partial class MultiMediaTestBase
    {
        private static byte[] ReadTestData(string name)
        {
            using var s = typeof(MultiMediaTestBase).Assembly.GetManifestResourceStream("TestData." + name)
                ?? throw new FileNotFoundException("embedded test data " + name);
            using var ms = new MemoryStream();
            if (name.EndsWith(".gz", StringComparison.Ordinal)) { using var gz = new GZipStream(s, CompressionMode.Decompress); gz.CopyTo(ms); }
            else s.CopyTo(ms);
            return ms.ToArray();
        }

        [TestMethod]
        public async Task AacDecoder_MatchesFfmpegOnAComfyUIMp4Track()
        {
            if (!OperatingSystem.IsBrowser() && !OperatingSystem.IsWindows()) throw new UnsupportedTestException("AAC decoding is Windows and browser only");
            var j = JsonDocument.Parse(ReadTestData("aac_lc_44k_stereo.packets.json")).RootElement;
            var asc = Convert.FromHexString(j.GetProperty("extradata_hex").GetString()!);
            int rate = j.GetProperty("sample_rate").GetInt32(), channels = j.GetProperty("channels").GetInt32();
            var packets = j.GetProperty("packets").EnumerateArray()
                .Select(p => ((ReadOnlyMemory<byte>)Convert.FromBase64String(p.GetProperty("data").GetString()!), p.GetProperty("pts").GetInt64() * 10_000_000 / rate))
                .ToList();

            using var decoder = await AudioDecoderFactory.CreateAacAsync(asc, rate, channels);
            if (decoder.Codec != "aac" || decoder.SampleRate != rate || decoder.Channels != channels)
                throw new Exception($"decoder reports {decoder.Codec} {decoder.SampleRate} Hz {decoder.Channels} ch, expected aac {rate} Hz {channels} ch");
            // The first packet is the encoder's priming (pts -1024): ffmpeg drops it and keeps the end padding.
            var pcm = await AudioDecoderFactory.DecodeAllAsync(decoder, packets, 1024);

            var refBytes = ReadTestData("aac_lc_44k_stereo.ffmpeg.f32.gz");
            var reference = new float[refBytes.Length / 4];
            Buffer.BlockCopy(refBytes, 0, reference, 0, refBytes.Length);
            var n = reference.Length / channels;
            if (pcm.Length != reference.Length) throw new Exception($"decoded {pcm.Length / channels} samples per channel, ffmpeg {n}");
            double max = 0, sum = 0;
            for (var i = 0; i < n; i++)
                for (var c = 0; c < channels; c++)
                {
                    var d = Math.Abs(pcm[i * channels + c] - reference[c * n + i]);
                    max = Math.Max(max, d);
                    sum += d;
                }
            var mean = sum / reference.Length;
            // Media Foundation vs ffmpeg measured 2026-12-15: max 1.5e-3, mean 6.4e-6. A wrong config, channel order or offset is 0.1 or more.
            if (mean > 1e-4 || max > 1e-2) throw new Exception($"differs from ffmpeg: max {max:E2}, mean {mean:E2}");
            Console.WriteLine($"AAC vs ffmpeg: {n} samples x {channels} ch, max |diff| {max:E2}, mean {mean:E2}");
        }
    }
}
