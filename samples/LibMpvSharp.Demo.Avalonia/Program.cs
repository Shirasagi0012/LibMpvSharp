using Avalonia;

namespace LibMpvSharp.Demo.Avalonia;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .UseWaylandWithFallback()
        .LogToTrace()
        .With(new Win32PlatformOptions { ColorMode = Win32ColorMode.ExtendedLinear, UseCompositionSwapChain = true })
        .With(new WaylandPlatformOptions
        {
            ColorPresentationPreferences =
            [
                WaylandColorPresentationMode.LinearRelative, WaylandColorPresentationMode.LinearPerceptual,
                WaylandColorPresentationMode.WindowsScRgbRelative, WaylandColorPresentationMode.WindowsScRgbPerceptual,
                WaylandColorPresentationMode.PqRelative, WaylandColorPresentationMode.PqPerceptual
            ]
        })
#if DEBUG
        .WithDeveloperTools()
#endif
        .StartWithClassicDesktopLifetime(args);
}
