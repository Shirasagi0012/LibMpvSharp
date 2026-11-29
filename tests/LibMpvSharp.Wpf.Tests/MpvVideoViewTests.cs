using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LibMpvSharp.Wpf.Tests;

public sealed partial class MpvVideoViewTests
{
    [Theory]
    [InlineData(MpvWpfBackend.Software)]
    [InlineData(MpvWpfBackend.D3D11Image)]
    [InlineData(MpvWpfBackend.Auto)]
    public Task ImageBackendsRenderOrientedVideoAndResizeWhenPaused(MpvWpfBackend requested) => OnSta(async () =>
    {
        using var scene = new Scene(requested);
        var backend = requested == MpvWpfBackend.Auto ? MpvWpfBackend.D3D11Image : requested;
        await scene.WaitForBackend(backend);
        await scene.Play();
        await scene.WaitForPicture(backend);
        Assert.Equal(1, scene.ReadyCount);

        scene.View.Width = 192;
        scene.View.Height = 128;
        await scene.WaitForPicture(backend);
        Assert.True(scene.Client.GetPropertyBool("pause"));
        scene.Close();
        Assert.False(scene.View.IsReady);
        Assert.Null(scene.View.ActiveBackend);
        Assert.False(scene.Client.IsDisposed);
        using var next = scene.Player.CreateSoftwareRenderContext();
    });

    [Fact]
    public Task CancellingWindowCloseReattachesThePlayer() => OnSta(async () =>
    {
        using var scene = new Scene(MpvWpfBackend.Software);
        await scene.WaitForBackend(MpvWpfBackend.Software);
        var window = Window.GetWindow(scene.View)!;
        window.Closing += CancelClose;
        try { scene.Close(); }
        finally { window.Closing -= CancelClose; }

        await scene.WaitForBackend(MpvWpfBackend.Software);
        Assert.Equal(2, scene.ReadyCount);
        Assert.Same(scene.Player, scene.View.Player);

        static void CancelClose(object? sender, System.ComponentModel.CancelEventArgs args) => args.Cancel = true;
    });

    [Fact]
    public Task NativeHostPlaysAndClearsWidBeforeDestruction() => OnSta(async () =>
    {
        using var scene = new Scene(MpvWpfBackend.NativeWindow);
        await scene.WaitForBackend(MpvWpfBackend.NativeWindow);
        await scene.Play();
        var hwnd = await scene.WaitForNativeVideo();
        scene.Client.SetProperty("pause", false);
        await Until(() => scene.Client.TryGetPropertyDouble("time-pos", out var position) && position > 0.1, "playing native video");
        scene.Close();
        Assert.Equal(0, IsWindow(hwnd));
        Assert.Equal(-1L, scene.Client.GetPropertyInt64("wid"));
        Assert.Equal("no", scene.Client.GetPropertyString("vid"));
        Assert.Equal("libmpv", scene.Client.GetPropertyString("vo"));
        Assert.False(scene.View.IsReady);
    });

    [Fact]
    public Task GpuPresentsChangingFramesDuringPlaybackAndUnloadsCleanly() => OnSta(async () =>
    {
        using var scene = new Scene(MpvWpfBackend.D3D11Image);
        await scene.WaitForBackend(MpvWpfBackend.D3D11Image);
        await scene.Play(animated: true);
        await scene.WaitForPicture(MpvWpfBackend.D3D11Image);
        scene.Client.SetProperty("pause", false);
        await scene.WaitForPicture(MpvWpfBackend.D3D11Image, reversed: true);
        scene.View.Backend = MpvWpfBackend.Software;
        await scene.WaitForBackend(MpvWpfBackend.Software);
        await scene.WaitForPicture(MpvWpfBackend.Software, reversed: true);
        Assert.False(scene.Client.GetPropertyBool("pause"));
        scene.RemoveView();
        await Until(() => !scene.View.IsReady, "Unloaded");
        Assert.Null(scene.View.ActiveBackend);
        using var next = scene.Player.CreateSoftwareRenderContext();
    });

    [Theory]
    [InlineData(MpvWpfBackend.Auto)]
    [InlineData(MpvWpfBackend.D3D11Image)]
    public Task UnshareableSizeFallsBackOnlyForAuto(MpvWpfBackend backend) => OnSta(async () =>
    {
        // Beyond the D3D11 2D dimension limit, with a small CPU framebuffer.
        using var scene = new Scene(backend, width: 20000, height: 8);
        if (backend == MpvWpfBackend.Auto)
        {
            await scene.WaitForBackend(MpvWpfBackend.Software);
            Assert.Null(scene.View.LastError);
        }
        else
        {
            await Until(() => scene.View.LastError is not null, "explicit GPU allocation failure");
            Assert.False(scene.View.IsReady);
            Assert.Null(scene.View.ActiveBackend);
        }
    });

    [Fact]
    public Task RuntimeSwitchesPreservePausedTrackAndClientCanReattach() => OnSta(async () =>
    {
        using var scene = new Scene(MpvWpfBackend.D3D11Image);
        await scene.WaitForBackend(MpvWpfBackend.D3D11Image);
        await scene.Play();
        await scene.WaitForPicture(MpvWpfBackend.D3D11Image);
        string track = scene.Client.GetPropertyString("vid");
        string selection = scene.Client.GetPropertyString("options/vid");
        scene.View.Backend = MpvWpfBackend.NativeWindow;
        await scene.WaitForBackend(MpvWpfBackend.NativeWindow);
        nint hwnd = await scene.WaitForNativeVideo();
        scene.View.Backend = MpvWpfBackend.Software;
        await scene.WaitForBackend(MpvWpfBackend.Software);
        await scene.WaitForPicture(MpvWpfBackend.Software);
        Assert.Equal(0, IsWindow(hwnd));
        Assert.Equal(-1L, scene.Client.GetPropertyInt64("wid"));

        scene.View.Backend = MpvWpfBackend.NativeWindow;
        scene.View.Backend = MpvWpfBackend.D3D11Image;
        await scene.WaitForBackend(MpvWpfBackend.D3D11Image);
        await scene.WaitForPicture(MpvWpfBackend.D3D11Image);
        Assert.Equal(4, scene.ReadyCount);
        scene.View.Player = null;
        await Until(() => !scene.View.IsReady, "client detach");
        Assert.Null(scene.View.ActiveBackend);
        Assert.False(scene.Client.IsDisposed);
        scene.View.Player = scene.Player;
        await scene.WaitForBackend(MpvWpfBackend.D3D11Image);
        await scene.WaitForPicture(MpvWpfBackend.D3D11Image);
        Assert.Equal(track, scene.Client.GetPropertyString("vid"));
        Assert.Equal(selection, scene.Client.GetPropertyString("options/vid"));
        Assert.True(scene.Client.GetPropertyBool("pause"));
    });

    [Fact]
    public Task ExplicitFailureClearsReadyAndCanRecover() => OnSta(async () =>
    {
        using var scene = new Scene(MpvWpfBackend.Software);
        using (var existing = scene.Player.CreateSoftwareRenderContext())
        {
            await Until(() => scene.View.LastError is not null, "explicit attach failure");
            Assert.IsType<InvalidOperationException>(scene.View.LastError);
            Assert.Null(scene.View.ActiveBackend);
            Assert.False(scene.View.IsReady);
            Assert.Equal(0, scene.ReadyCount);
        }
        scene.View.Backend = MpvWpfBackend.D3D11Image;
        await scene.WaitForBackend(MpvWpfBackend.D3D11Image, ignorePreviousError: true);
        Assert.Null(scene.View.LastError);
    });

    private sealed class Scene : IDisposable
    {
        private readonly string _clip = Path.Combine(Path.GetTempPath(), $"mpv-wpf-{Guid.NewGuid():N}.y4m");
        private readonly Window _window;
        private readonly Grid _layers;
        public MpvPlayer Player { get; }
        public MpvClient Client { get; }
        public MpvVideoView View { get; }
        public int ReadyCount { get; private set; }

        public Scene(MpvWpfBackend backend, int width = 96, int height = 64)
        {
            Player = MpvPlayer.Create(configure: c =>
            {
                c.SetOption("vo", "libmpv");
                c.SetOption("ao", "null");
                c.SetOption("pause", true);
            });
            Client = Player.CreateClient();
            View = new MpvVideoView { Player = Player, Backend = backend, Width = width, Height = height };
            View.Ready += (_, _) =>
            {
                Assert.True(View.Dispatcher.CheckAccess());
                ReadyCount++;
            };
            _layers = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            _layers.Children.Add(View);
            _layers.Children.Add(new Border
            {
                Background = Brushes.Lime, Width = 8, Height = 8,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            });
            _window = new Window
            {
                Width = 260, Height = 200, Content = _layers, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
            };
            _window.Show();
        }

        public Task WaitForBackend(MpvWpfBackend backend, bool ignorePreviousError = false) => Until(() =>
        {
            if (!ignorePreviousError && View.LastError is { } error)
                throw new InvalidOperationException($"Attaching {backend}", error);
            return View.IsReady && View.ActiveBackend == backend;
        }, $"{backend} ready");

        public async Task Play(bool animated = false)
        {
            WriteClip(_clip, animated);
            await Task.Run(() => Client.Command("loadfile", _clip));
        }

        public async Task<nint> WaitForNativeVideo()
        {
            var host = Assert.IsAssignableFrom<HwndHost>(PresenterVisual());
            var hwnd = host.Handle;
            Assert.NotEqual(0, hwnd);
            Assert.Equal((long)(uint)(nuint)hwnd, Client.GetPropertyInt64("wid"));
            await Until(() => GetWindow(hwnd, 5 /* GW_CHILD */) != 0 &&
                Client.TryGetPropertyBool("vo-configured", out var ready) && ready, "embedded mpv child window");
            Assert.Equal("gpu-next", Client.GetPropertyString("current-vo"));
            return hwnd;
        }

        public Task WaitForPicture(MpvWpfBackend backend, bool reversed = false)
        {
            string observed = "";
            return Until(() =>
            {
                if (View.LastError is { } error)
                    throw new InvalidOperationException("Rendering video", error);
                var image = Assert.IsType<Image>(PresenterVisual());
                DpiScale dpi = VisualTreeHelper.GetDpi(View);
                int width = (int)Math.Ceiling(View.Width * dpi.DpiScaleX);
                int height = (int)Math.Ceiling(View.Height * dpi.DpiScaleY);
                if (backend == MpvWpfBackend.Software)
                {
                    var bitmap = Assert.IsType<WriteableBitmap>(image.Source);
                    Assert.Equal(PixelFormats.Bgr32, bitmap.Format);
                    observed = Describe(bitmap);
                    return bitmap.PixelWidth == width && bitmap.PixelHeight == height && Oriented(bitmap, reversed);
                }

                var surface = Assert.IsType<D3DImage>(image.Source);
                observed = $"front={surface.IsFrontBufferAvailable}, surface={surface.PixelWidth}x{surface.PixelHeight}, expected={width}x{height}";
                if (!surface.IsFrontBufferAvailable || surface.PixelWidth != width || surface.PixelHeight != height)
                    return false;
                var composed = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                composed.Render(_layers);
                var center = Sample(composed, width / 2, height / 2);
                observed += $", {Describe(composed)}, center={center}";
                return Oriented(composed, reversed) && center.G > 200 && center.R < 45 && center.B < 45;
            }, $"{backend} video colors and dimensions", () => observed);
        }

        private UIElement PresenterVisual() => ((Decorator)VisualTreeHelper.GetChild(View, 0)).Child;
        public void RemoveView() => _layers.Children.Remove(View);
        public void Close() => _window.Close();
        public void Dispose()
        {
            if (_window.IsVisible)
                Close();
            Client.Dispose();
            Player.Dispose();
            File.Delete(_clip);
        }
    }

    private static bool Oriented(BitmapSource bitmap, bool reversed)
    {
        var top = Sample(bitmap, bitmap.PixelWidth / 2, bitmap.PixelHeight / 4);
        var bottom = Sample(bitmap, bitmap.PixelWidth / 2, 3 * bitmap.PixelHeight / 4);
        if (reversed)
            (top, bottom) = (bottom, top);
        return top.R > 180 && top.G < 60 && top.B < 60 && bottom.B > 180 && bottom.G < 60 && bottom.R < 60;
    }

    private static string Describe(BitmapSource bitmap) =>
        $"{bitmap.PixelWidth}x{bitmap.PixelHeight}, top={Sample(bitmap, bitmap.PixelWidth / 2, bitmap.PixelHeight / 4)}, bottom={Sample(bitmap, bitmap.PixelWidth / 2, 3 * bitmap.PixelHeight / 4)}";

    private static Color Sample(BitmapSource bitmap, int x, int y)
    {
        byte[] bgra = new byte[4];
        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), bgra, 4, 0);
        return Color.FromRgb(bgra[2], bgra[1], bgra[0]);
    }

    // Raw YUV4MPEG2 is seekable and works with both packaged FFmpeg builds.
    private static void WriteClip(string path, bool animated)
    {
        const int width = 96, height = 64;
        using var file = File.Create(path);
        file.Write(Encoding.ASCII.GetBytes($"YUV4MPEG2 W{width} H{height} F25:1 Ip A1:1 C420jpeg\n"));
        var frame = new byte[width * height * 3 / 2];
        int offset = 0;
        foreach (var (length, top, bottom) in new[] { (width * height, 81, 41), (width * height / 4, 90, 240), (width * height / 4, 240, 110) })
        {
            frame.AsSpan(offset, length / 2).Fill((byte)top);
            frame.AsSpan(offset + length / 2, length / 2).Fill((byte)bottom);
            offset += length;
        }
        for (int i = 0; i < 250; i++)
        {
            if (animated && i == 25)
            {
                frame.AsSpan(0, width * height).Reverse();
                frame.AsSpan(width * height, width * height / 4).Reverse();
                frame.AsSpan(width * height * 5 / 4).Reverse();
            }
            file.Write("FRAME\n"u8);
            file.Write(frame);
        }
    }

    private static async Task Until(Func<bool> predicate, string description, Func<string>? diagnostic = null)
    {
        var elapsed = Stopwatch.StartNew();
        while (!predicate())
        {
            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(12), $"Timed out waiting for {description}. {diagnostic?.Invoke()}");
            await Task.Delay(25);
        }
    }

    private static Task OnSta(Func<Task> test)
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(async () =>
            {
                try { await test(); result.SetResult(); }
                catch (Exception error) { result.SetException(error); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
            });
            Dispatcher.Run();
        }) { IsBackground = true, Name = "WPF integration test" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task.WaitAsync(TimeSpan.FromSeconds(45));
    }

    [LibraryImport("user32")]
    private static partial nint GetWindow(nint hwnd, uint command);
    [LibraryImport("user32")]
    private static partial int IsWindow(nint hwnd);
}
