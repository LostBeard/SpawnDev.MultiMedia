# TestData

- `aac_lc_44k_stereo.packets.json`: the AAC track of an AV1 MP4 written by ComfyUI's SaveVideo (ComfyUI bef11fc, PyAV 18.1.0 / libavcodec
  62.28.102 `aac` encoder): AudioSpecificConfig (`extradata_hex`, AAC-LC 44.1 kHz stereo), 45 packets (base64) with pts in 1/44100 s. The
  first packet (pts -1024) is the encoder priming. Source signal: 1 s, left a 220 -> 880 Hz sweep at 0.4, right 440 Hz at 0.3.
- `aac_lc_44k_stereo.ffmpeg.f32.gz`: what ComfyUI's LoadVideo returns for that track (ffmpeg's decoder via PyAV): float32 LE, channels x
  samples (2 x 45056): the priming dropped, the end padding kept.

Made by SpawnGen's `_scratch/av1-fixtures/make_av1_fixtures.py` + `aac_packets.py` (2026-12-15).
