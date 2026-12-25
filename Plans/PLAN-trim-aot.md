# Trimming and AOT

TJ, 2026-12-24: AOT and trim support in our libraries is the aim wherever it is possible.

## Where it stands (branch lore/trim-aot, on 2.6.3)
- `IsTrimmable` and `IsAotCompatible` set for a trial: 30 warnings, all in `SpawnDev.MultiMedia/Windows/*.cs`. 26 x IL2050 (P/Invoke with COM interfaces), 4 x IL2072 (`Activator.CreateInstance(Type.GetTypeFromCLSID(..))`). Nothing in the browser's part, nothing with JSON.
- Browser: every way into the Windows part is behind `OperatingSystem.IsWindows()`, so it falls out of a trimmed app. The library is small there (0.18 MB as gzip), this is about being correct, not about bytes.
- Windows desktop: the part uses .NET's built-in COM (`[ComImport]`, 32 interfaces, 13 `DllImport`, 70 `Marshal.ReleaseComObject`). A trimmed app has that switched off unless it asks for it, and Native AOT has none. So `IsAotCompatible` would be a false promise today.

## Step 1: trimmable
`IsTrimmable` and the analyzers on, `IsAotCompatible` not yet. The demo published trimmed, its browser tests run against that build.

## Step 2: generated COM, then `IsAotCompatible`
- `[ComImport]` to `[GeneratedComInterface]`, `[DllImport]` to `[LibraryImport]`, in this order, each with its tests green before the next: Media Foundation and H.264 / AAC (tests: H264Encoder, H264Decoder, AacDecoder, ColorAndRateControl), WASAPI (AudioPlayer), DXGI (display capture), DirectShow (camera).
- Watch: the order of the methods IS the interface, a method that returns `int` needs `[PreserveSig]` as now; `object` parameters need their own marshaller; `VARIANT` in `IPropertyBag` (`[MarshalAs(UnmanagedType.Struct)] out object`) needs `ComVariant`.
- `Marshal.ReleaseComObject` does not take generated objects: use `UniqueComInterfaceMarshaller<T>` for what is made per frame, and `ComObject.FinalRelease()`. A frame path that waits for the garbage collector would hold hundreds of samples: measure the memory over a few thousand frames before and after.
- Proof: a console app published with Native AOT that encodes and decodes H.264, decodes AAC and plays a tone. Camera and display capture need a PC that has them.

### Found while preparing step 2 (2026-12-24)
- Decoder: it gave out the coded frame (640x368 for 640x360) with unwritten lines in it. Fixed on lore/visible-picture: `MF_MT_MINIMUM_DISPLAY_APERTURE`.
- Encoder: `Encode` never releases its input buffer and sample, `DrainOutput` not the 1 MB buffer of a round that gave nothing. They wait for the garbage collector. To fix with the conversion.
- The numbers to meet, 640x360, 2,000 frames coded and decoded in turn on NV1080: 9.1 s, 8,383,371 bytes coded (SHA-256 begins 439E73514EED760C), 68 MB at most; AAC, 20 times the test track: 84 ms (B880DEC1718FB6DA).

### Step 2 is done (lore/generated-com, 2026-12-24)
- Media Foundation (H.264, AAC, the camera's source reader), WASAPI, DirectShow and DXGI are generated COM. `IsAotCompatible` is set, and a trimming or AOT warning ends the build. `Windows/Com.cs` holds how objects are wrapped, passed on and let go.
- Against the numbers above: every coded byte the same (439E73514EED760C, AAC B880DEC1718FB6DA), 8.9 s instead of 9.6 measured right before it, 56 MB at most instead of 68.
- Devices beside the state before it, on NV1080: the same list, playback, microphone (Steam Streaming), and the Twitch virtual camera gives the same picture; opened 61 times, no growth beyond that of the old state.
- Screen capture had never worked (IDXGIOutputDuplication lacked the four functions of IDXGIObject). Now 99.97 % of 22,950 points are those of Windows' own screenshot, 1680x1050, opened 41 times.
- `tools/AotCheck` and `.github/workflows/aot.yml`: the same program as it is, trimmed and as Native AOT has to print the same results.
- A real camera (Creative Senz3D VF0780, plugged in by TJ for it), through Media Foundation, 2.6.3 beside the new state: both 640x360 NV12, 30 pictures a second, none of a wrong size, opened ten times each, no growth.

### Found on the way, still open
- OBS Virtual Camera: its pin is not marked as a capture pin, so it was refused (E_INVALIDARG). Any video pin is tried now. While OBS is not running the grabber is still not connected, and opening it says so; with OBS running it is not tried.
- Screen capture ended when Windows took the desktop away: it goes on now (lore/screen-comes-back, 2026-12-25). Seen on NV1080 with a second desktop on the screen (`SwitchDesktop`, what the locked screen does too) for 2 and 12 seconds: 2.7.1 ends, the new state is muted and has pictures again after 0.22 to 0.27 s, no growth in handles.
  NOT seen: the locked screen itself, and a change of the display mode (it changes a setting of the PC; the new size comes from the same code that opens the capture the first time).
- A monitor turned to portrait is not tried: Windows hands its picture out unturned.

## Not done
Linux part: see Docs/linux.md, not looked at for this.
