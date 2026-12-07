# LibMpvSharp

Modern C# bindings and UI video presenters for mainline `libmpv` targeting .NET 11.

## Projects

| Path | Purpose |
| --- | --- |
| `LibMpv.Interop/` | Low-level C ABI bindings generated from `mpv/include/mpv/` via ClangSharp. |
| `LibMpvSharp/` | Managed player and client APIs, typed properties, commands, events, hooks, custom streams and OpenGL/D3D11/software rendering. |
| `LibMpvSharp.Avalonia/` | Avalonia `MpvVideoView` supporting `CompositionSurface` (Windows D3D11 / Linux DMA-BUF), `SkiaCustomVisual` (Skia Lease), `OpenGl` (`OpenGlControlBase` with X11/Wayland display plumbing), and `NativeWindow` (`NativeControlHost`). |
| `LibMpvSharp.Wpf/` | WPF `MpvVideoView` supporting double-buffered `D3D11Image` (`D3D11` -> `D3D9Ex` -> `D3DImage`), `NativeWindow` (`HwndHost`), and `Software` (`WriteableBitmap`). |
| `LibMpvSharp.Native/` | Pure SDK-style NuGet packaging project for per-RID native `libmpv` runtime packages (`LGPL` / `GPL`). |
| `samples/LibMpvSharp.Demo.Shared/` | UI-agnostic strict-MVVM playback model, live media/playback statistics, and JSON settings persistence. |
| `samples/LibMpvSharp.Demo.Avalonia/` | Avalonia XAML video player demo (includes Wayland fallback via `.UseWaylandWithFallback()`). |
| `samples/LibMpvSharp.Demo.Wpf/` | WPF XAML video player demo. |
| `tests/` | xUnit test suites for core bindings, Avalonia, WPF, and shared demo logic. |
| `mpv/` | Upstream `mpv` submodule (mainline, including `render_d3d11.h`). |

## Player and client lifetime

`MpvPlayer.Create` applies startup options and returns an initialized playback core. Create a client for each independent command and event connection. Each client has its own subscriptions, hooks and pending requests, while playback state is shared.

```csharp
using var player = MpvPlayer.Create(config => config.SetOption("vo", "libmpv"));
using var playback = player.CreateClient("playback");
using var renderer = player.CreateSoftwareRenderContext();

await playback.CommandAsync("loadfile", path);
```

Closing a client faults its pending requests with `ObjectDisposedException`. A native shutdown or a failed event pump faults them with `InvalidOperationException`. Later calls on that client preserve the original cause. On native shutdown, the client detaches after delivering the shutdown event. If its dispatcher rejects work or throws, the client starts closing before raising `UnhandledEventException`. Other clients can continue using the player after that dispatcher failure.

Register custom stream protocols on the player. They remain available to later clients even after the registering code closes its playback client. Closing the player detaches all its clients and waits for the native core to exit.

Typed property observations expose `TryGetValue(out value)` and `GetValueOrDefault(fallback)`. For example, an unavailable `time-pos` can be displayed as zero, while an unavailable `volume` observation can leave a saved setting alone. The synchronous `TryGetProperty*` methods return `false` for a missing or temporarily unavailable property. An unsupported conversion or other native failure throws `MpvException`. Calls on a closed client preserve its termination exception.

The rendering host must dispose the active render context before closing the player. Closing a player with a live renderer throws and can be retried after release. For OpenGL, keep the original GL context current during disposal. If it has already been lost, the host cannot safely free that renderer and the native core stays allocated.

Render workers that previously used `SetUpdateCallback(() => wake.Set())` can pass the event directly to `SetUpdateSignal(wake)`. UI hosts can use `SetUpdateCallback(dispatcher, redraw)` and observe its task alongside playback. Registration takes effect immediately. The task completes when the registration is replaced, cleared with `SetUpdateSignal(null)`, or disposed with the context. It faults if dispatch or the callback fails. With `AdvancedControl` enabled, register promptly and call `Update()` on the render thread after every wake, including while paused. That thread must stay independent of synchronous calls into the playback core.

OpenGL and D3D11 contexts accept `MpvGpuRenderFrameOptions` for vertical flipping, color depth and target-time blocking. Both provide `SetIccProfile` for use with mpv's `icc-profile-auto` option. Software render calls take an optional `disableTargetTimeBlocking` argument. To inspect the next frame on any backend, call `GetNextFrameInfo()` and check the result's `HasFrame` property before using its timing information.

In Avalonia and WPF, bind the view's `Player` property. Avalonia hosts can await `view.DetachAsync()` while the UI dispatcher is running to release the view's rendering resources before handing the player to another view or disposing it. When an Avalonia view unbinds a player with video enabled, it switches the player to mpv's `null` video output and restores the selected track. Playback can continue without a visible video surface. Inside a client event handler, use `DisposeAsync` and yield back to the event pump so it can finish the current callback.

## Build and Run

With the .NET 11 SDK installed, stage the locked Windows runtime (defaults to `LGPL` for the host RID) and run the full solution tests or demos:

```sh
python tools/fetch-libmpv.py
dotnet build LibMpvSharp.slnx
dotnet test LibMpvSharp.slnx
```

Run the demos:

```sh
dotnet run --project samples/LibMpvSharp.Demo.Avalonia
dotnet run --project samples/LibMpvSharp.Demo.Wpf
```

Tests and samples set `<UseMpvNativeRuntime>true</UseMpvNativeRuntime>`, handled centrally by `Directory.Build.targets`, which copies staged assets from `artifacts/native/{flavor}/{rid}/` to the output directory. Pass `-p:MpvNativeFlavor=GPL` to test against a staged GPL build.

## Native Runtimes and NuGet Packaging

The four library packages (`LibMpv.Interop`, `LibMpvSharp`, `LibMpvSharp.Avalonia`, `LibMpvSharp.Wpf`) are **pure managed** and ship no native binaries.

Native runtimes are published strictly per license flavor and RID (`LibMpvSharp.Native.{LGPL|GPL}.{rid}`, e.g. `LibMpvSharp.Native.LGPL.win-x64` or `LibMpvSharp.Native.LGPL.win-arm64`) so NuGet restore only downloads the architectures your app actually targets. Referencing both `LGPL` and `GPL` flavors in the same project fails at build time. To load a custom native binary instead, call `LibMpv.Interop.MpvNativeLibrary.SetPath(path)` before the first libmpv call. On Linux and macOS, the loader also resolves system-installed `libmpv.so.2` / `libmpv.2.dylib`.

Pack and verify against real local `.nupkg` packages:

```sh
python tools/fetch-libmpv.py --all
dotnet pack LibMpvSharp.Native -p:MpvFlavor=LGPL -p:MpvRid=win-x64 -o artifacts/packages
dotnet test LibMpvSharp.slnx -p:UseNativeNuGet=true -p:MpvNativeFlavor=LGPL
```

- `tools/fetch-libmpv.py` verifies ZIP and extracted file SHA-256 digests against `tools/libmpv.lock.json` (using `GITHUB_TOKEN` or `gh auth token`, or `--local-dir` / `--mirror-base-url`).
- `.github/workflows/pack.yml` is a manual-trigger (`workflow_dispatch`) workflow that fetches locked upstream builds, runs `dotnet pack LibMpvSharp.Native` for each flavor/RID combination, runs tests and RID publish verification against the real packages, packs all four managed libraries + `.snupkg` symbols, verifies managed packages contain no native binaries or native dependencies, and uploads packages with `SHA256SUMS`.

## Regenerate Interop Bindings

Requires Python 3.10+ and `clang`:

```sh
git submodule update --init
dotnet tool restore
python tools/bindings/generate.py
```
