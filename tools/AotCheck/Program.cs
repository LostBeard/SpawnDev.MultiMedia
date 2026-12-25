// The Windows part in a program of its own: dotnet publish -p:PublishAot=true, or -p:PublishTrimmed=true, or as it is. All three have to print the same results: AotCheck.exe <frames> <aac_lc_44k_stereo.packets.json>
using SpawnDev.MultiMedia; using System.Diagnostics; using System.Security.Cryptography;

int frames = int.Parse(args[0]); const int W = 640, H = 360; var me = Process.GetCurrentProcess(); long Mb() { me.Refresh(); return me.PrivateMemorySize64 >> 20; }
var nv12 = new byte[W * H * 3 / 2]; using var coded = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); using var seen = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long most = 0, bytes = 0; int pictures = 0; long start = Mb(); var t = Stopwatch.StartNew();
using (var enc = VideoEncoderFactory.CreateH264(W, H, 30, 1_000_000)) using (var dec = VideoDecoderFactory.CreateH264())
{
    void See(IEnumerable<VideoFrame> fs) { foreach (var f in fs) { pictures++; seen.AppendData(f.Data.Span); } }
    for (int i = 0; i < frames; i++)
    {
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) nv12[y * W + x] = (byte)(((x + i * 3) ^ (y + i)) & 255); nv12.AsSpan(W * H).Fill((byte)(100 + i % 50));
        var o = enc.Encode(nv12, i * 333_333L, 333_333L); if (o != null) { coded.AppendData(o); bytes += o.Length; See(dec.Decode(o, i * 333_333L)); }
        if (i % 50 == 0) most = Math.Max(most, Mb());
    }
}
Console.WriteLine($"H.264: {frames} frames in {t.ElapsedMilliseconds} ms, {bytes} bytes {Convert.ToHexString(coded.GetHashAndReset())[..16]}, {pictures} pictures {Convert.ToHexString(seen.GetHashAndReset())[..16]}; memory {start} MB at the start, {most} at most, {Mb()} at the end; dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
// AAC: a whole track, over and over
var j = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(args[1])).RootElement; int rate = j.GetProperty("sample_rate").GetInt32(), ch = j.GetProperty("channels").GetInt32(); var packets = j.GetProperty("packets").EnumerateArray().Select(p => ((ReadOnlyMemory<byte>)Convert.FromBase64String(p.GetProperty("data").GetString()!), p.GetProperty("pts").GetInt64() * 10_000_000 / rate)).ToList();
t.Restart(); int samples = 0; for (int round = 0; round < Math.Max(1, frames / 100); round++) { using var d = await AudioDecoderFactory.CreateAacAsync(Convert.FromHexString(j.GetProperty("extradata_hex").GetString()!), rate, ch); var pcm = await AudioDecoderFactory.DecodeAllAsync(d, packets, 1024); samples += pcm.Length; seen.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan())); }
Console.WriteLine($"AAC: {samples} samples in {t.ElapsedMilliseconds} ms {Convert.ToHexString(seen.GetHashAndReset())[..16]}; memory {Mb()} MB");
// What the PC has: a list of its devices, and a picture of the screen. Neither is an error where there is none (a build machine).
Console.WriteLine($"devices: {(await MediaDevices.EnumerateDevices()).Length >= 0}");
try { using var m = await MediaDevices.GetDisplayMedia(); var v = (IVideoTrack)m.GetVideoTracks()[0]; var got = new TaskCompletionSource<VideoFrame>(); v.OnFrame += f => got.TrySetResult(f); var f = await got.Task.WaitAsync(TimeSpan.FromSeconds(5)); Console.WriteLine($"screen: {f.Width == v.Width && f.Height == v.Height && f.Data.Length == f.Width * f.Height * 4}"); }
catch (Exception e) { Console.WriteLine($"screen: {e.Message}"); }
