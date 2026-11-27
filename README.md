# LibMpvSharp

C# bindings for libmpv targeting .NET 11.

| Path | Purpose |
| --- | --- |
| `LibMpv.Interop/` | Low-level C ABI bindings with generated sources in `LibMpv.Interop/Generated/`. |
| `LibMpvSharp/` | Managed API built on `LibMpv.Interop`. |
| `tests/LibMpvSharp.Tests/` | xUnit project for interop and managed API tests. |
| `mpv/` | Upstream mpv submodule. The public libmpv headers are in `mpv/include/mpv/`. |

With the .NET 11 SDK installed, run these commands from the repository root.

```sh
dotnet build LibMpvSharp.slnx
```

## Run the tests with libmpv

On Windows x64, stage the default LGPL runtime and run the tests. Use
`--rid win-arm64` on Windows ARM64. Fetch requires Python 3.10+. Downloads
from GitHub use `GITHUB_TOKEN` or an authenticated GitHub CLI.

```sh
python eng/native/prepare.py fetch --flavor lgpl --rid win-x64
dotnet test LibMpvSharp.slnx
```

Tests and samples that import `eng/native/NativeRuntime.props` copy runtime
assets from `artifacts/native/{flavor}/{rid}/` to their build output. Set
`-p:MpvNativeFlavor=GPL` to select a staged GPL build. On win-x64 an existing
`artifacts/libmpv-ci/` can also supply the runtime for local development.
Its own license file identifies the flavor.

## Package and consume the runtime

`LibMpv.Interop` and `LibMpvSharp` are managed packages. Applications can
reference one native meta-package (`LibMpvSharp.Native.LGPL` or
`LibMpvSharp.Native.GPL`), or a single RID package such as
`LibMpvSharp.Native.LGPL.win-x64`. To use a custom library, call
`LibMpv.Interop.MpvNativeLibrary.SetPath(path)` before the first libmpv call.

```sh
python eng/native/prepare.py fetch
python eng/native/prepare.py pack
dotnet test LibMpvSharp.slnx -p:UseNativeNuGet=true -p:MpvNativeFlavor=LGPL
```

Fetch verifies the ZIP and extracted files against `eng/native/native.lock.json`.
For archived GitHub artifacts, use `fetch --local-dir <directory>` or
`fetch --mirror-base-url <url>` with files named `<artifact-id>.zip`.
Pack writes to `artifacts/packages/`. Use `--rid` for an individual runtime
or the default `--rid all` to include the exact-version meta-packages.
The manual **Pack NuGet packages** workflow also builds managed packages and
symbols, verifies the selected flavors and publishes a downloadable checksum manifest.

## Regenerate the bindings

Require Python 3.10+ and `clang`.
Run the following from the repository root:

```sh
git submodule update --init
dotnet tool restore
python tools/bindings/generate.py
```

The project builds from the generated C# sources. Supply the native
library and its dependencies when running an application.
