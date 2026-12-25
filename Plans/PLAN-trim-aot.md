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

## Not done
Linux part: see Docs/linux.md, not looked at for this.
