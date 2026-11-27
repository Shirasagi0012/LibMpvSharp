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
