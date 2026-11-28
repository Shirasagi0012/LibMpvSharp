using System.Runtime.InteropServices;

namespace LibMpvSharp.Avalonia;

internal sealed partial class DisplayConnection(bool x11, nint handle, bool owned) : IDisposable
{
    public nint Handle => handle;
    public MpvOpenGlInitOptions Options(Func<string, nint> resolve, MpvVideoRenderer renderer) => new(resolve)
    {
        Renderer = renderer,
        X11Display = x11 ? handle : 0,
        WaylandDisplay = x11 ? 0 : handle
    };

    public static DisplayConnection Open(bool x11, MpvNativeDisplayProvider? provider)
    {
        if (!OperatingSystem.IsLinux()) return new(false, 0, false);
        var borrowed = x11 ? provider?.X11Display : provider?.WaylandDisplay;
        if (borrowed.GetValueOrDefault() != 0) return new(x11, borrowed!.Value, false);
        var connection = x11 ? XOpenDisplay(0) : wl_display_connect(0);
        if (connection == 0)
            throw new InvalidOperationException(x11 ? "XOpenDisplay failed." : "wl_display_connect failed.");
        return new(x11, connection, true);
    }

    public void Dispose()
    {
        if (!owned) return;
        if (x11) XCloseDisplay(handle);
        else wl_display_disconnect(handle);
    }

    [LibraryImport("libX11.so.6")] private static partial nint XOpenDisplay(nint name);
    [LibraryImport("libX11.so.6")] private static partial int XCloseDisplay(nint display);
    [LibraryImport("libwayland-client.so.0")] private static partial nint wl_display_connect(nint name);
    [LibraryImport("libwayland-client.so.0")] private static partial void wl_display_disconnect(nint display);
}
