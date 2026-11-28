# LibMpvSharp

Modern C# bindings and UI video presenters for mainline `libmpv` targeting .NET 11.

## Projects

| Path | Purpose |
| --- | --- |
| `LibMpv.Interop/` | Low-level C ABI bindings generated from `mpv/include/mpv/` via ClangSharp. |
| `LibMpvSharp/` | Idiomatic managed API (`MpvClient`, typed properties/commands/events, hooks, streams, OpenGL/D3D11/Software render contexts). |
| `LibMpvSharp.Avalonia/` | Avalonia `MpvVideoView` supporting `CompositionSurface` (Windows D3D11 / Linux DMA-BUF), `SkiaCustomVisual` (Skia Lease), `OpenGl` (`OpenGlControlBase` with X11/Wayland display plumbing), and `NativeWindow` (`NativeControlHost`). |
| `LibMpvSharp.Wpf/` | WPF `MpvVideoView` supporting double-buffered `D3D11Image` (`D3D11` -> `D3D9Ex` -> `D3DImage`), `NativeWindow` (`HwndHost`), and `Software` (`WriteableBitmap`). |
| `samples/LibMpvSharp.Demo.Shared/` | UI-agnostic strict-MVVM playback model, live media/playback statistics, and JSON settings persistence. |
| `samples/LibMpvSharp.Demo.Avalonia/` | Avalonia XAML video player demo (includes Wayland fallback via `.UseWaylandWithFallback()`). |
| `samples/LibMpvSharp.Demo.Wpf/` | WPF XAML video player demo. |
| `tests/` | xUnit test suites for core bindings, Avalonia, WPF, and shared demo logic. |
| `mpv/` | Upstream `mpv` submodule (mainline, including `render_d3d11.h`). |

## Build and Run

With the .NET 11 SDK installed, stage the locked Windows runtime and run the full solution tests or demos:

```sh
python eng/native/prepare.py fetch --flavor lgpl --rid win-x64
dotnet build LibMpvSharp.slnx
dotnet test LibMpvSharp.slnx
```

Run the demos:

```sh
dotnet run --project samples/LibMpvSharp.Demo.Avalonia
dotnet run --project samples/LibMpvSharp.Demo.Wpf
```

Tests and samples import `eng/native/NativeRuntime.props`, which copies staged assets from `artifacts/native/{flavor}/{rid}/` to the output directory. Pass `-p:MpvNativeFlavor=GPL` to test against a staged GPL build. On `win-x64`, an existing `artifacts/libmpv-ci/` folder is also recognized as a local fallback.

## Native Runtimes and NuGet Packaging

The four library packages (`LibMpv.Interop`, `LibMpvSharp`, `LibMpvSharp.Avalonia`, `LibMpvSharp.Wpf`) are **pure managed** and ship no native binaries.

Applications opt into a license flavor explicitly by referencing either a meta-package (`LibMpvSharp.Native.LGPL` or `LibMpvSharp.Native.GPL`) or a RID-specific package (`LibMpvSharp.Native.{LGPL|GPL}.{rid}`). Referencing both flavors in the same project fails at build time. To load a custom native binary instead, call `LibMpv.Interop.MpvNativeLibrary.SetPath(path)` before the first libmpv call. On Linux and macOS, the loader also resolves system-installed `libmpv.so.2` / `libmpv.2.dylib`.

Pack and verify against real local `.nupkg` packages:

```sh
python eng/native/prepare.py fetch
python eng/native/prepare.py pack
dotnet test LibMpvSharp.slnx -p:UseNativeNuGet=true -p:MpvNativeFlavor=LGPL
```

- `prepare.py fetch` verifies ZIP and extracted file SHA-256 digests against `eng/native/native.lock.json` (using `GITHUB_TOKEN` or `gh auth token`, or `--local-dir` / `--mirror-base-url`).
- `.github/workflows/pack.yml` is a manual-trigger (`workflow_dispatch`) workflow that packs both native flavors (LGPL and GPL), runs tests and RID publish verification against the real packages, packs all four managed libraries + `.snupkg` symbols, verifies managed packages contain no native binaries or native dependencies, and uploads packages with `SHA256SUMS`.

## Regenerate Interop Bindings

Requires Python 3.10+ and `clang`:

```sh
git submodule update --init
dotnet tool restore
python tools/bindings/generate.py
```
