using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Rendering.Composition;
using SkiaSharp;
using Xunit.Sdk;

namespace LibMpvSharp.Avalonia.Tests;

public sealed partial class WindowsPlaybackTests(WindowsDesktop desktop) : IClassFixture<WindowsDesktop>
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

    [WindowsDesktopFact]
    public Task SwitchesAndReattachesWhilePaused() => desktop.Run(() =>
        WithWindow(MpvAvaloniaBackend.Auto, ExerciseSwitching));

    [WindowsDesktopFact]
    public Task ReplacesClientDuringHiddenSkiaInitialization() => desktop.Run(() =>
        WithWindow(MpvAvaloniaBackend.SkiaCustomVisual, async (_, view, original, path) =>
        {
            view.IsVisible = false;
            await Until(() => ElementComposition.GetElementChildVisual(view) is CompositionCustomVisual,
                "creation of the hidden Skia visual", view);
            using var replacement = new MpvClient();
            replacement.SetOption("ao", "null");
            replacement.Initialize();
            view.Client = replacement;
            view.Backend = MpvAvaloniaBackend.CompositionSurface;
            view.IsVisible = true;
            await WaitReady(view, MpvAvaloniaBackend.CompositionSurface);
            using var previousContext = original.CreateSoftwareRenderContext(new());
            await Task.Run(() => replacement.Command("loadfile", path));
            await CheckColorBars(view);
            view.Client = null;
            await Until(() => !view.IsReady && view.ActiveBackend == null, "release of the replacement client", view);
        }));

    private static async Task WithWindow(MpvAvaloniaBackend backend, Func<Window, MpvVideoView, MpvClient, string, Task> exercise)
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}.y4m");
        WriteColorBars(path);
        using var client = new MpvClient();
        client.SetOption("vo", "libmpv");
        client.SetOption("ao", "null");
        client.SetOption("keep-open", "yes");
        client.SetOption("osd-level", 0L);
        client.Initialize();

        var view = new MpvVideoView { Backend = backend, Client = client };
        var window = new Window { Content = view, Width = 192, Height = 144, Title = "libmpv integration test" };
        window.Show();
        try
        {
            await exercise(window, view, client, path);
        }
        finally
        {
            window.Close();
            await Task.Run(() => client.Command("stop"));
            File.Delete(path);
        }
    }

    private static async Task ExerciseSwitching(Window window, MpvVideoView view, MpvClient client, string path)
    {
        var readyCount = 0;
        view.Ready += (_, _) => readyCount++;
        await WaitReady(view, MpvAvaloniaBackend.CompositionSurface);
        await Task.Run(() => client.Command("loadfile", path));
        await CheckColorBars(view);
        await Task.Run(() => client.SetProperty("pause", true));
        foreach (var backend in new[] { MpvAvaloniaBackend.SkiaCustomVisual, MpvAvaloniaBackend.OpenGl,
                     MpvAvaloniaBackend.NativeWindow, MpvAvaloniaBackend.CompositionSurface })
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
        view.Client = null;
        await Until(() => view.ActiveBackend == null && !view.IsReady, "the client to detach", view);
        Assert.False(client.IsDisposed);
        using var reclaimed = client.CreateSoftwareRenderContext(new());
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
            using var snapshot = await visual.Compositor.CreateCompositionVisualSnapshot(visual, 1);
            using var png = new MemoryStream();
            snapshot.Save(png, PngBitmapEncoderOptions.Default);
            png.Position = 0;
            using var pixels = SKBitmap.Decode(png);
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
                correct &= edge.Red < 50 && edge.Green < 50 && edge.Blue < 50;
            }
            if (correct) return;
            if (time.Elapsed > TimeSpan.FromSeconds(8))
                throw new XunitException($"{view.ActiveBackend} expected {(secondPattern ? "green above yellow" : "red above blue")}, observed {top} above {bottom}. " +
                    string.Join(", ", new[] { "vid", "options/vid", "path", "time-pos", "vo", "current-vo", "pause" }
                        .Select(key => $"{key}={(view.Client!.TryGetPropertyString(key, out var value) ? value : "<unavailable>")}")));
            await Task.Delay(40);
        }
    }

    private static void WriteColorBars(string path)
    {
        using var output = File.Create(path);
        output.Write("YUV4MPEG2 W64 H48 F25:1 Ip A1:1 C420jpeg\n"u8);
        // Planar limited-range BT.601. Change both bars halfway through the clip.
        for (var frame = 0; frame < 150; frame++)
        {
            output.Write("FRAME\n"u8);
            var planes = frame < 75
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
