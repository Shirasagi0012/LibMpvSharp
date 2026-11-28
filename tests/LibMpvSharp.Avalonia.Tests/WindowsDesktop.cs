using Avalonia;
using Avalonia.Threading;

namespace LibMpvSharp.Avalonia.Tests;

public sealed class WindowsDesktop : IDisposable
{
    internal static bool Extended => Environment.GetEnvironmentVariable("LIBMPV_TEST_SDR_WINDOW") != "1";
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread? _thread;

    public WindowsDesktop()
    {
        if (!OperatingSystem.IsWindows()) return;
        _thread = new Thread(Main) { IsBackground = true, Name = "Avalonia playback tests" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    private void Main()
    {
        try
        {
            AppBuilder.Configure<Application>().UsePlatformDetect()
                .With(new Win32PlatformOptions
                {
                    RenderingMode = [Win32RenderingMode.AngleEgl],
                    ColorMode = Extended ? Win32ColorMode.ExtendedLinear : Win32ColorMode.Standard,
                    UseCompositionSwapChain = true
                })
                .SetupWithoutStarting();
            _started.SetResult();
            Dispatcher.UIThread.MainLoop(_stop.Token);
        }
        catch (Exception e) { _started.TrySetException(e); }
    }

    public async Task Run(Func<Task> test)
    {
        await _started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await Dispatcher.UIThread.InvokeAsync(test).WaitAsync(TimeSpan.FromMinutes(2));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(10));
        _stop.Dispose();
    }
}
