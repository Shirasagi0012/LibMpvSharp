using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Rendering.Composition;
using SkiaSharp;
using Xunit.Sdk;

namespace LibMpvSharp.Avalonia.Tests;

public sealed partial class WindowsPlaybackTests(WindowsDesktop desktop, Xunit.Abstractions.ITestOutputHelper output) : IClassFixture<WindowsDesktop>
{
    [WindowsTheory]
    [InlineData(MpvAvaloniaBackend.CompositionSurface)]
    [InlineData(MpvAvaloniaBackend.SkiaCustomVisual)]
    [InlineData(MpvAvaloniaBackend.OpenGl)]
    [InlineData(MpvAvaloniaBackend.NativeWindow)]
    public Task StartsPlaybackWithRequestedBackend(MpvAvaloniaBackend backend) => desktop.Run(() =>
        WithWindow(backend, async (window, view, client, path) =>
        {
            await WaitReady(view, backend);
            await Task.Run(() => client.Command("loadfile", path));
            if (backend == MpvAvaloniaBackend.NativeWindow)
            {
                await Until(() => client.TryGetPropertyDouble("time-pos", out var pos) && pos > 0.1,
                    "native playback to advance", view);
                Assert.Equal("gpu-next", client.GetPropertyString("current-vo"));
                Assert.True(IsChild(window.TryGetPlatformHandle()!.Handle, (nint)client.GetPropertyInt64("wid")) != 0);
            }
            else
            {
                await CheckColorBars(view);
                await Task.Run(() => client.Command("seek", "4", "absolute+exact"));
                await CheckColorBars(view, secondPattern: true);
            }
        }));

    [WindowsTheory]
    [InlineData(MpvAvaloniaBackend.CompositionSurface)]
    [InlineData(MpvAvaloniaBackend.SkiaCustomVisual)]
    public Task ContinuesPresentingDuringResize(MpvAvaloniaBackend backend) => desktop.Run(() =>
        WithWindow(backend, async (window, view, client, path) =>
        {
            await WaitReady(view, backend);
            await Task.Run(() => client.Command("loadfile", path));
            await CheckColorBars(view);

            var changes = await SampleResize(window, view, 540, 84);
            Assert.True(changes >= 2, $"Only {changes} video pattern changes during continuous resize.");

            await Task.Run(() =>
            {
                client.SetProperty("pause", true);
                client.Command("seek", "0", "absolute+exact");
            });
            await CheckColorBars(view);
            Assert.Equal(0, await SampleResize(window, view, 256, 50));
            await CheckColorBars(view);

            var resizing = ResizeWindow(window, 400, 36);
            var other = backend == MpvAvaloniaBackend.SkiaCustomVisual
                ? MpvAvaloniaBackend.CompositionSurface : MpvAvaloniaBackend.SkiaCustomVisual;
            await Task.Delay(60);
            view.Backend = other;
            await Task.WhenAll(resizing, WaitReady(view, other));
            await CheckColorBars(view);

            window.Width += 48;
            window.Close();
            await Until(() => view.ActiveBackend == null, "the resized presenter to detach", view);
        }, animateBars: true));

    private static async Task<int> SampleResize(Window window, MpvVideoView view, double width, int steps)
    {
        var visual = ElementComposition.GetElementVisual(view)!;
        var resizing = ResizeWindow(window, width, steps);
        int changes = 0;
        bool? previous = null;
        try
        {
            while (!resizing.IsCompleted)
            {
                if (view.LastError != null) throw view.LastError;
                using var pixels = await Snapshot(visual);
                int x = pixels.Width / 2, y = pixels.Height / 3;
                int videoWidth = Enumerable.Range(0, pixels.Width).Count(i => IsColorBar(pixels.GetPixel(i, y)));
                int videoHeight = Enumerable.Range(0, pixels.Height).Count(i => IsColorBar(pixels.GetPixel(x, i)));
                Assert.True(videoHeight > 0 && Math.Abs(videoWidth - videoHeight * 4.0 / 3) <= 4,
                    $"{view.ActiveBackend} drew {videoWidth}x{videoHeight} of 4:3 video in a {pixels.Width}x{pixels.Height} snapshot.");

                bool green = pixels.GetPixel(x, y).Green > 160;
                if (previous.HasValue && green != previous) changes++;
                previous = green;
                await Task.Delay(20);
            }
        }
        finally { await resizing; }
        return changes;
    }

    private static bool IsColorBar(SKColor pixel) => pixel.Red > 120 || pixel.Green > 120 || pixel.Blue > 120;

    private static async Task ResizeWindow(Window window, double width, int steps)
    {
        double start = window.Width;
        for (int step = 1; step <= steps; step++)
        {
            window.Width = start + (width - start) * step / steps;
            await Task.Delay(12);
        }
    }

    [WindowsDesktopFact]
    public Task SwitchesAndReattachesWhilePaused() => desktop.Run(() =>
        WithWindow(MpvAvaloniaBackend.Auto, ExerciseSwitching));

    [WindowsDesktopFact]
    public Task HandsPausedPlayerToAnotherView() => desktop.Run(() =>
        WithWindow(MpvAvaloniaBackend.CompositionSurface, async (window, view, client, path) =>
        {
            await WaitReady(view, MpvAvaloniaBackend.CompositionSurface);
            client.SetProperty("pause", true);
            await Task.Run(() => client.Command("loadfile", path));
            await CheckColorBars(view);
            var track = client.GetPropertyString("vid");
            client.SetProperty("vid", track);
            await Task.Run(() => client.Command("seek", "4", "absolute+exact"));
            await CheckColorBars(view, secondPattern: true);
            var position = client.GetPropertyDouble("time-pos");

            await view.DetachAsync();
            Assert.Equal(path, client.GetPropertyString("path"));
            Assert.Equal("null", client.GetPropertyString("current-vo"));
            Assert.Equal(track, client.GetPropertyString("options/vid"));
            Assert.Equal(track, client.GetPropertyString("vid"));
            Assert.InRange(client.GetPropertyDouble("time-pos"), position - 0.04, position + 0.04);

            client.SetProperty("vid", "auto");
            var next = new MpvVideoView { Backend = MpvAvaloniaBackend.CompositionSurface, Player = client.Player };
            window.Content = next;
            try
            {
                await WaitReady(next, MpvAvaloniaBackend.CompositionSurface);
                await CheckColorBars(next, secondPattern: true);
                Assert.Equal("auto", client.GetPropertyString("options/vid"));
                Assert.Equal(track, client.GetPropertyString("vid"));
                Assert.True(client.GetPropertyBool("pause"));
                Assert.InRange(client.GetPropertyDouble("time-pos"), position - 0.04, position + 0.04);
                client.SetProperty("pause", false);
                await Until(() => client.GetPropertyDouble("time-pos") > position + 0.1, "handed-off playback to advance", next);
            }
            finally { await next.DetachAsync(); }
        }));

    [WindowsDesktopFact]
    public Task DetachCompletesWhileSkiaIsStillStarting() => desktop.Run(() =>
        WithWindow(MpvAvaloniaBackend.SkiaCustomVisual, async (_, view, client, _) =>
        {
            view.IsVisible = false;
            await Until(() => ElementComposition.GetElementChildVisual(view) is CompositionCustomVisual,
                "creation of the hidden Skia visual", view);
            Assert.False(view.IsReady);
            await Task.WhenAll(view.DetachAsync(), view.DetachAsync()).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Null(view.Player);
            using var renderer = client.Player.CreateSoftwareRenderContext();
        }));

    [WindowsDesktopFact]
    public Task ReplacesPlayerDuringHiddenSkiaInitialization() => desktop.Run(() =>
        WithWindow(MpvAvaloniaBackend.SkiaCustomVisual, async (_, view, original, path) =>
        {
            view.IsVisible = false;
            await Until(() => ElementComposition.GetElementChildVisual(view) is CompositionCustomVisual,
                "creation of the hidden Skia visual", view);
            using var replacement = MpvPlayer.Create(c => c.SetOption("ao", "null"));
            using var replacementClient = replacement.CreateClient();
            view.Player = replacement;
            try
            {
                view.Backend = MpvAvaloniaBackend.CompositionSurface;
                view.IsVisible = true;
                await WaitReady(view, MpvAvaloniaBackend.CompositionSurface);
                using var previousContext = original.Player.CreateSoftwareRenderContext(new());
                await Task.Run(() => replacementClient.Command("loadfile", path));
                await CheckColorBars(view);
            }
            finally { await view.DetachAsync(); }
        }));

    private static async Task WithWindow(MpvAvaloniaBackend backend, Func<Window, MpvVideoView, MpvClient, string, Task> exercise,
        bool animateBars = false)
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}.y4m");
        WriteColorBars(path, animateBars);
        using var player = MpvPlayer.Create(config =>
        {
            config.SetOption("vo", "libmpv");
            config.SetOption("ao", "null");
            config.SetOption("keep-open", "yes");
            config.SetOption("osd-level", 0L);
        });
        using var client = player.CreateClient();

        var view = new MpvVideoView { Backend = backend, Player = player };
        var window = new Window { Content = view, Width = 192, Height = 144, Title = "libmpv integration test" };
        window.Show();
        try
        {
            await exercise(window, view, client, path);
        }
        finally
        {
            await view.DetachAsync();
            window.Close();
            await Task.Run(() => client.Command("stop"));
            File.Delete(path);
        }
    }

    private static async Task ExerciseSwitching(Window window, MpvVideoView view, MpvClient client, string path)
    {
        var readyCount = 0;
        view.Ready += (_, _) => readyCount++;
        await WaitReady(view, MpvAvaloniaBackend.SkiaCustomVisual);
        await Task.Run(() => client.Command("loadfile", path));
        await CheckColorBars(view);
        await Task.Run(() => client.SetProperty("pause", true));
        foreach (var backend in new[] { MpvAvaloniaBackend.CompositionSurface, MpvAvaloniaBackend.OpenGl,
                     MpvAvaloniaBackend.NativeWindow, MpvAvaloniaBackend.SkiaCustomVisual })
        {
            view.Backend = backend;
            await WaitReady(view, backend);
            Assert.True(client.GetPropertyBool("pause"));
            if (backend == MpvAvaloniaBackend.NativeWindow)
            {
                var wid = client.GetPropertyInt64("wid");
                Assert.True(wid > 0 && IsChild(window.TryGetPlatformHandle()!.Handle, (nint)wid) != 0);
                await Until(() => client.TryGetPropertyString("current-vo", out var vo) && vo == "gpu-next",
                    "mpv to select its native VO", view);
                var start = client.GetPropertyDouble("time-pos");
                client.SetProperty("pause", false);
                await Until(() => client.GetPropertyDouble("time-pos") > start + 0.08, "embedded playback to advance", view);
                client.SetProperty("pause", true);
            }
            else
                await CheckColorBars(view);

            var oldWidth = view.Bounds.Width;
            window.Width += 32;
            await Until(() => view.Bounds.Width >= oldWidth + 30, "window layout", view);
            if (backend != MpvAvaloniaBackend.NativeWindow) await CheckColorBars(view);

            window.Content = null;
            await Until(() => view.ActiveBackend == null && !view.IsReady, "the view to detach", view);
            window.Content = view;
            await WaitReady(view, backend);
            if (backend != MpvAvaloniaBackend.NativeWindow) await CheckColorBars(view);
        }
        Assert.Equal(9, readyCount);

        // Coalesce intermediate requests without creating another client or reloading the file.
        view.Backend = MpvAvaloniaBackend.OpenGl;
        view.Backend = MpvAvaloniaBackend.NativeWindow;
        view.Backend = MpvAvaloniaBackend.SkiaCustomVisual;
        await WaitReady(view, MpvAvaloniaBackend.SkiaCustomVisual);
        await CheckColorBars(view);
        window.Content = null;
        await Until(() => view.ActiveBackend == null && !view.IsReady, "the view to detach", view);
        window.Content = view;
        await WaitReady(view, MpvAvaloniaBackend.SkiaCustomVisual);
        await CheckColorBars(view);
        view.Backend = MpvAvaloniaBackend.NativeWindow;
        view.NativeVo = "nonexistent-test-vo";
        await Until(() => view.LastError != null, "explicit backend failure", view);
        Assert.Null(view.ActiveBackend);
        Assert.False(view.IsReady);
        view.Backend = MpvAvaloniaBackend.CompositionSurface;
        await WaitReady(view, MpvAvaloniaBackend.CompositionSurface);
        Assert.Null(view.LastError);
        await CheckColorBars(view);
        await view.DetachAsync();
        Assert.Null(view.ActiveBackend);
        Assert.False(view.IsReady);
        Assert.False(client.IsDisposed);
        using var reclaimed = client.Player.CreateSoftwareRenderContext(new());
    }

    private static Task WaitReady(MpvVideoView view, MpvAvaloniaBackend backend)
        => Until(() => view.ActiveBackend == backend && view.IsReady, $"{backend} readiness", view);

    private static async Task Until(Func<bool> predicate, string expected, MpvVideoView view)
    {
        var time = Stopwatch.StartNew();
        while (!predicate())
        {
            if (view.LastError != null) throw new InvalidOperationException(expected, view.LastError);
            if (time.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException($"Waiting for {expected}.");
            await Task.Delay(30);
        }
    }

    private static async Task CheckColorBars(MpvVideoView view, bool secondPattern = false)
    {
        var visual = ElementComposition.GetElementVisual(view)!;
        var time = Stopwatch.StartNew();
        while (true)
        {
            if (view.LastError != null) throw view.LastError;
            using var pixels = await Snapshot(visual);
            var top = pixels.GetPixel(pixels.Width / 2, pixels.Height / 3);
            var bottom = pixels.GetPixel(pixels.Width / 2, pixels.Height * 2 / 3);
            var correct = secondPattern
                ? top.Green > 160 && top.Red < 90 && bottom.Red > 160 && bottom.Green > 160
                : top.Red > 160 && top.Blue < 90 && bottom.Blue > 160 && bottom.Red < 90;
            // Widening the window while paused must recompute the pillarbox. Stretching the
            // old frame would preserve both center colors but color this margin incorrectly.
            int margin = (pixels.Width - pixels.Height * 4 / 3) / 2;
            if (margin > 4)
            {
                var edge = pixels.GetPixel(margin - 3, pixels.Height / 3);
                var inside = pixels.GetPixel(margin + 3, pixels.Height / 3);
                correct &= edge.Red < 50 && edge.Green < 50 && edge.Blue < 50 && IsColorBar(inside);
            }
            if (correct) return;
            if (time.Elapsed > TimeSpan.FromSeconds(8))
            {
                using var diagnosticClient = view.Player!.CreateClient();
                throw new XunitException($"{view.ActiveBackend} expected {(secondPattern ? "green above yellow" : "red above blue")}, observed {top} above {bottom}. " +
                    string.Join(", ", new[] { "vid", "options/vid", "path", "time-pos", "vo", "current-vo", "pause" }
                        .Select(key => $"{key}={(diagnosticClient.TryGetPropertyString(key, out var value) ? value : "<unavailable>")}")));
            }
            await Task.Delay(40);
        }
    }

    private static async Task<SKBitmap> Snapshot(CompositionVisual visual)
    {
        using var snapshot = await visual.Compositor.CreateCompositionVisualSnapshot(visual, 1);
        using var png = new MemoryStream();
        snapshot.Save(png, PngBitmapEncoderOptions.Default);
        png.Position = 0;
        return SKBitmap.Decode(png);
    }

    private static void WriteColorBars(string path, bool animateBars)
    {
        using var output = File.Create(path);
        output.Write("YUV4MPEG2 W64 H48 F25:1 Ip A1:1 C420jpeg\n"u8);
        // Planar limited-range BT.601. The resize test alternates both bars during playback.
        for (var frame = 0; frame < 150; frame++)
        {
            output.Write("FRAME\n"u8);
            bool firstPattern = animateBars ? frame % 10 < 5 : frame < 75;
            var planes = firstPattern
                ? new[] { (1536, 81, 41), (384, 90, 240), (384, 240, 110) }
                : new[] { (1536, 145, 210), (384, 54, 16), (384, 34, 146) };
            foreach (var (count, top, bottom) in planes)
            {
                for (var i = 0; i < count; i++) output.WriteByte((byte)top);
                for (var i = 0; i < count; i++) output.WriteByte((byte)bottom);
            }
        }
    }

    [LibraryImport("user32.dll")] private static partial int IsChild(nint parent, nint child);

    private sealed class WindowsTheoryAttribute : TheoryAttribute
    {
        public WindowsTheoryAttribute()
        {
            if (!OperatingSystem.IsWindows()) Skip = "Requires Win32, ANGLE and D3D11.";
        }
    }

    private sealed class WindowsDesktopFactAttribute : FactAttribute
    {
        public WindowsDesktopFactAttribute()
        {
            if (!OperatingSystem.IsWindows()) Skip = "Requires Win32, ANGLE and D3D11.";
        }
    }
}
