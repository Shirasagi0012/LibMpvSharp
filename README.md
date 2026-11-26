# LibMpvSharp

C# bindings for libmpv targeting .NET 11. The initial workspace provides the
projects and upstream headers for binding development.

| Path | Purpose |
| --- | --- |
| `LibMpv.Interop/` | Low-level C ABI bindings. Generated sources will live in `LibMpv.Interop/Generated/`. |
| `LibMpvSharp/` | Managed API built on `LibMpv.Interop`. |
| `tests/LibMpvSharp.Tests/` | xUnit project for interop and managed API tests. |
| `mpv/` | Upstream mpv submodule. The public libmpv headers are in `mpv/include/mpv/`. |

With the .NET 11 SDK installed, run these commands from the repository root.

```sh
git submodule update --init --recursive
dotnet tool restore
dotnet build LibMpvSharp.slnx
```
