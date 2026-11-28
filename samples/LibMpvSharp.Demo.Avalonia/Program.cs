using Avalonia;

namespace LibMpvSharp.Demo.Avalonia;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .UseWaylandWithFallback()
        .LogToTrace()
#if DEBUG
        .WithDeveloperTools()
#endif
        .StartWithClassicDesktopLifetime(args);
}
