using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// AAC decoder on the Microsoft AAC Decoder Media Foundation Transform (<c>CLSID_CMSAACDecMFT</c>): raw AAC access units in, interleaved
    /// 32-bit float out. The stream is described by its AudioSpecificConfig (an MP4 esds or Matroska CodecPrivate), passed to the MFT as the
    /// tail of a HEAACWAVEINFO in <c>MF_MT_USER_DATA</c> with payload type 0 (raw).
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class WindowsAacDecoder : IAudioDecoder
    {
        private static readonly Guid ClsidAacDecoder = new("32D186A7-218F-4C75-8876-DD77273A8999");
        private static readonly Guid MFAudioFormat_AAC = new("00001610-0000-0010-8000-00AA00389B71");
        private static readonly Guid MFAudioFormat_Float = new("00000003-0000-0010-8000-00AA00389B71");
        private static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new("37E48BF5-645E-4C5B-89DE-ADA9E29B696A");
        private static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new("5FAEEAE7-0290-4C31-9E8A-C534F68D9DBA");
        private static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new("F2DEB57F-40FA-4764-AA33-ED4F2D1FF669");
        private static readonly Guid MF_MT_AAC_PAYLOAD_TYPE = new("BFBABE79-7434-4D1C-94F0-72A3B9E17188");
        private static readonly Guid MF_MT_USER_DATA = new("B6BC765F-4C3B-40A4-BD51-2535B66FE09D");
        private const int MF_E_NOTACCEPTING = unchecked((int)0xC00D6D75);
        private const uint MFT_OUTPUT_STREAM_PROVIDES_SAMPLES = 0x100;

        private IMFTransform? _transform;
        private bool _disposed;
        private uint _outputBufferSize;
        private bool _providesSamples;

        /// <inheritdoc/>
        public string Codec => "aac";
        /// <inheritdoc/>
        public int SampleRate { get; private set; }
        /// <inheritdoc/>
        public int Channels { get; private set; }

        /// <summary>A decoder for the stream <paramref name="audioSpecificConfig"/> describes.</summary>
        public WindowsAacDecoder(byte[] audioSpecificConfig, int sampleRate, int channels)
        {
            MediaFoundationRuntime.EnsureStarted();
            var clsid = ClsidAacDecoder;
            var iid = typeof(IMFTransform).GUID;
            MF.ThrowOnFailure(H264MFT.CoCreateInstance(ref clsid, IntPtr.Zero, H264MFT.CLSCTX_INPROC_SERVER, ref iid, out var unk));
            _transform = (IMFTransform)unk;
            try
            {
                MF.ThrowOnFailure(MF.MFCreateMediaType(out var inType));
                try
                {
                    var major = MF.MF_MT_MAJOR_TYPE; var audio = MF.MFMediaType_Audio;
                    MF.ThrowOnFailure(inType.SetGUID(ref major, ref audio));
                    var sub = MF.MF_MT_SUBTYPE; var aac = MFAudioFormat_AAC;
                    MF.ThrowOnFailure(inType.SetGUID(ref sub, ref aac));
                    var k = MF_MT_AUDIO_SAMPLES_PER_SECOND; MF.ThrowOnFailure(inType.SetUINT32(ref k, (uint)sampleRate));
                    k = MF_MT_AUDIO_NUM_CHANNELS; MF.ThrowOnFailure(inType.SetUINT32(ref k, (uint)channels));
                    k = MF_MT_AUDIO_BITS_PER_SAMPLE; MF.ThrowOnFailure(inType.SetUINT32(ref k, 16));
                    k = MF_MT_AAC_PAYLOAD_TYPE; MF.ThrowOnFailure(inType.SetUINT32(ref k, 0)); // raw access units
                    // HEAACWAVEINFO after the WAVEFORMATEX: wPayloadType, wAudioProfileLevelIndication (0xFE: not specified), wStructType,
                    // wReserved1 (all 16-bit), dwReserved2 (32-bit), then the AudioSpecificConfig.
                    var userData = new byte[12 + audioSpecificConfig.Length];
                    userData[2] = 0xFE;
                    audioSpecificConfig.CopyTo(userData, 12);
                    var h = GCHandle.Alloc(userData, GCHandleType.Pinned);
                    try
                    {
                        k = MF_MT_USER_DATA;
                        MF.ThrowOnFailure(inType.SetBlob(ref k, h.AddrOfPinnedObject(), (uint)userData.Length));
                    }
                    finally { h.Free(); }
                    MF.ThrowOnFailure(_transform.SetInputType(0, inType, 0));
                }
                finally { Marshal.ReleaseComObject(inType); }

                ChooseFloatOutput();
                MF.ThrowOnFailure(_transform.ProcessMessage(H264MFT.MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, UIntPtr.Zero));
                MF.ThrowOnFailure(_transform.ProcessMessage(H264MFT.MFT_MESSAGE_NOTIFY_START_OF_STREAM, UIntPtr.Zero));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void ChooseFloatOutput()
        {
            for (uint i = 0; ; i++)
            {
                var hr = _transform!.GetOutputAvailableType(0, i, out var type);
                if (hr < 0) throw new NotSupportedException($"the AAC decoder offers no float output (0x{hr:X8})");
                try
                {
                    var sub = MF.MF_MT_SUBTYPE;
                    type.GetGUID(ref sub, out var subtype);
                    if (subtype != MFAudioFormat_Float) continue;
                    MF.ThrowOnFailure(_transform.SetOutputType(0, type, 0));
                    var k = MF_MT_AUDIO_SAMPLES_PER_SECOND; MF.ThrowOnFailure(type.GetUINT32(ref k, out var rate));
                    k = MF_MT_AUDIO_NUM_CHANNELS; MF.ThrowOnFailure(type.GetUINT32(ref k, out var ch));
                    SampleRate = (int)rate; Channels = (int)ch;
                    MF.ThrowOnFailure(_transform.GetOutputStreamInfo(0, out var info));
                    _outputBufferSize = info.cbSize;
                    _providesSamples = (info.dwFlags & MFT_OUTPUT_STREAM_PROVIDES_SAMPLES) != 0;
                    return;
                }
                finally { Marshal.ReleaseComObject(type); }
            }
        }

        /// <inheritdoc/>
        public Task<float[]> DecodeAsync(ReadOnlyMemory<byte> packet, long timestamp100ns)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var output = new List<float[]>();
            if (!packet.IsEmpty)
            {
                MF.ThrowOnFailure(H264MFT.MFCreateMemoryBuffer((uint)packet.Length, out var buffer));
                MF.ThrowOnFailure(buffer.Lock(out var p, out _, out _));
                try { packet.Span.CopyTo(SpanAt(p, packet.Length)); }
                finally { buffer.Unlock(); }
                MF.ThrowOnFailure(buffer.SetCurrentLength(packet.Length));
                MF.ThrowOnFailure(H264MFT.MFCreateSample(out var sample));
                MF.ThrowOnFailure(sample.AddBuffer(buffer));
                MF.ThrowOnFailure(sample.SetSampleTime(timestamp100ns));
                var hr = _transform!.ProcessInput(0, sample, 0);
                if (hr == MF_E_NOTACCEPTING)
                {
                    // Full: drain, then offer the packet again.
                    Drain(output);
                    hr = _transform.ProcessInput(0, sample, 0);
                }
                Marshal.ReleaseComObject(sample);
                Marshal.ReleaseComObject(buffer);
                MF.ThrowOnFailure(hr);
            }
            Drain(output);
            return Task.FromResult(Concat(output));
        }

        /// <inheritdoc/>
        public Task<float[]> FlushAsync()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var output = new List<float[]>();
            MF.ThrowOnFailure(_transform!.ProcessMessage(H264MFT.MFT_MESSAGE_COMMAND_DRAIN, UIntPtr.Zero));
            Drain(output);
            return Task.FromResult(Concat(output));
        }

        private static unsafe Span<byte> SpanAt(IntPtr p, int length) => new((void*)p, length);

        private void Drain(List<float[]> output)
        {
            while (true)
            {
                IMFSample? outSample = null;
                IMFMediaBuffer? outBuffer = null;
                if (!_providesSamples)
                {
                    MF.ThrowOnFailure(H264MFT.MFCreateSample(out outSample));
                    MF.ThrowOnFailure(H264MFT.MFCreateMemoryBuffer(Math.Max(_outputBufferSize, 2048u * 8 * 4), out outBuffer));
                    MF.ThrowOnFailure(outSample.AddBuffer(outBuffer));
                }
                var data = new H264MFT.MFT_OUTPUT_DATA_BUFFER[1];
                data[0].pSample = outSample != null ? Marshal.GetIUnknownForObject(outSample) : IntPtr.Zero;
                var hr = _transform!.ProcessOutput(0, 1, data, out _);
                var returned = data[0].pSample;
                try
                {
                    if (hr == H264MFT.MF_E_TRANSFORM_NEED_MORE_INPUT) return;
                    MF.ThrowOnFailure(hr);
                    var done = outSample ?? (IMFSample)Marshal.GetObjectForIUnknown(returned);
                    MF.ThrowOnFailure(done.ConvertToContiguousBuffer(out var contiguous));
                    MF.ThrowOnFailure(contiguous.Lock(out var p, out _, out var length));
                    try
                    {
                        var floats = new float[length / 4];
                        Marshal.Copy(p, floats, 0, floats.Length);
                        output.Add(floats);
                    }
                    finally
                    {
                        contiguous.Unlock();
                        Marshal.ReleaseComObject(contiguous);
                        if (outSample == null) Marshal.ReleaseComObject(done);
                    }
                }
                finally
                {
                    if (returned != IntPtr.Zero) Marshal.Release(returned);
                    if (outSample != null) Marshal.ReleaseComObject(outSample);
                    if (outBuffer != null) Marshal.ReleaseComObject(outBuffer);
                }
            }
        }

        private static float[] Concat(List<float[]> parts)
        {
            if (parts.Count == 1) return parts[0];
            var result = new float[parts.Sum(p => p.Length)];
            var at = 0;
            foreach (var p in parts) { p.CopyTo(result, at); at += p.Length; }
            return result;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_transform != null)
            {
                try
                {
                    _transform.ProcessMessage(H264MFT.MFT_MESSAGE_NOTIFY_END_OF_STREAM, UIntPtr.Zero);
                    _transform.ProcessMessage(H264MFT.MFT_MESSAGE_NOTIFY_END_STREAMING, UIntPtr.Zero);
                }
                catch { /* best-effort teardown */ }
                Marshal.ReleaseComObject(_transform);
                _transform = null;
            }
        }
    }
}
