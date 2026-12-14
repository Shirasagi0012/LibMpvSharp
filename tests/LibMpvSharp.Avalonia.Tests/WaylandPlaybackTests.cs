using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace LibMpvSharp.Avalonia.Tests;

public sealed class WaylandPlaybackTests
{
    private const string ExpectedBackend = "LIBMPV_TEST_WAYLAND_BACKEND";

    private sealed class WaylandFactAttribute : FactAttribute
    {
        public WaylandFactAttribute()
        {
            if (!OperatingSystem.IsLinux() || string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ExpectedBackend)))
                Skip = $"Set {ExpectedBackend} to the expected Auto backend in a native Wayland session.";
        }
    }

    [WaylandFact]
    public async Task AutoSelectsExpectedBackendAndAllowsExplicitOpenGl()
    {
        using var stop = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                AppBuilder.Configure<Application>().UseWayland().UseSkia().UseHarfBuzz().SetupWithoutStarting();
                started.SetResult();
                Dispatcher.UIThread.MainLoop(stop.Token);
            }
            catch (Exception e) { started.TrySetException(e); }
        }) { IsBackground = true, Name = "Wayland playback test" };
        thread.Start();
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await Dispatcher.UIThread.InvokeAsync(PlayAsync).WaitAsync(TimeSpan.FromSeconds(45));
        }
        finally
        {
            stop.Cancel();
            thread.Join(TimeSpan.FromSeconds(5));
        }
    }

    private static async Task PlayAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var player = MpvPlayer.Create(c => c.SetOption("vo", "libmpv"));
        using var client = player.CreateClient();
        var view = new MpvVideoView { Player = player };
        var window = new Window { Content = view, Width = 320, Height = 180, ShowActivated = false };
        try
        {
            window.Show();
            await Until(() => view.IsReady);
            Assert.True(view.IsWayland);
            Assert.Equal(Environment.GetEnvironmentVariable(ExpectedBackend), view.ActiveBackend.ToString());
            await client.CommandAsync("loadfile", "av://lavfi:testsrc2=size=320x180:rate=60");
            await Until(() => client.TryGetPropertyDouble("time-pos", out var pos) && pos > 0.5);
            client.SetProperty("pause", true);
            var position = client.GetPropertyDouble("time-pos");
            var switched = false;
            view.Ready += (_, _) => switched = true;
            view.Backend = MpvAvaloniaBackend.OpenGl;
            await Until(() => switched);
            Assert.Equal(MpvAvaloniaBackend.OpenGl, view.ActiveBackend);
            Assert.True(client.GetPropertyBool("pause"));
            client.SetProperty("pause", false);
            await Until(() => client.GetPropertyDouble("time-pos") > position + 0.5);
        }
        finally
        {
            await view.DetachAsync();
            window.Close();
        }

        async Task Until(Func<bool> condition)
        {
            while (!condition())
            {
                if (view.LastError is { } error) throw error;
                await Task.Delay(20, timeout.Token);
            }
        }
    }
}
