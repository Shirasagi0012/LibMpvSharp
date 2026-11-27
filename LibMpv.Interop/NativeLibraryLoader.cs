using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace LibMpv.Interop;

internal static class NativeLibraryLoader
{
    private static readonly Lock LoadLock = new();
    private static nint _handle;
    private static string? _libraryPath;

    internal static void SetPath(string libraryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryPath);
        lock (LoadLock)
        {
            if (_handle != 0)
                throw new InvalidOperationException("libmpv has already been loaded.");

            _libraryPath = Path.GetFullPath(libraryPath);
        }
    }

    [SuppressMessage("Usage", "CA2255", Justification = "Register the resolver before any generated P/Invoke runs.")]
    [ModuleInitializer]
    internal static void Initialize()
    {
        NativeLibrary.SetDllImportResolver(typeof(NativeMethods).Assembly, Resolve);
    }

    private static nint Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != "libmpv")
        {
            return 0;
        }

        lock (LoadLock)
        {
            if (_handle == 0)
            {
                _handle = _libraryPath is null
                    ? LoadDefault(assembly, searchPath)
                    : NativeLibrary.Load(_libraryPath);
            }

            return _handle;
        }
    }

    private static nint LoadDefault(Assembly assembly, DllImportSearchPath? searchPath)
    {
        string name = GetLibraryFileName();
        string staged = Path.Combine(AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", name);
        return File.Exists(staged) ? NativeLibrary.Load(staged) : NativeLibrary.Load(name, assembly, searchPath);
    }

    private static string GetLibraryFileName()
    {
        const uint apiMajor = NativeMethods.MPV_CLIENT_API_VERSION >> 16;

        if (OperatingSystem.IsWindows())
        {
            return $"libmpv-{apiMajor}.dll";
        }

        if (OperatingSystem.IsLinux())
        {
            return $"libmpv.so.{apiMajor}";
        }

        if (OperatingSystem.IsMacOS())
        {
            return $"libmpv.{apiMajor}.dylib";
        }

        throw new PlatformNotSupportedException("The libmpv library name is unknown on this platform.");
    }
}
