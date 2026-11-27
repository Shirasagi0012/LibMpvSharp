namespace LibMpv.Interop;

/// <summary>Configures the native library used by the libmpv bindings.</summary>
public static class MpvNativeLibrary
{
    /// <summary>Selects a library file to load on the first libmpv call. Relative paths are resolved now.</summary>
    /// <exception cref="InvalidOperationException">The native library has already been loaded.</exception>
    public static void SetPath(string libraryPath) => NativeLibraryLoader.SetPath(libraryPath);
}
