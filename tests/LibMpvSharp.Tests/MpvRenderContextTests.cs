using System.Collections.Concurrent;

namespace LibMpvSharp.Tests;

public sealed class MpvRenderContextTests
{
    [Fact]
    public void ValidationAndLifecycleGuards_WorkAsExpected()
    {
        Assert.Throws<ArgumentNullException>(() => new MpvOpenGlInitOptions(null!));
        Assert.Throws<ArgumentException>(() => new MpvD3d11InitOptions(0));

        using var uninitialized = new MpvClient(new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Manual });
        Assert.Throws<InvalidOperationException>(() => uninitialized.CreateSoftwareRenderContext());

        using MpvClient client = CreateLibMpvClient();

        long tUs1 = client.GetTimeMicroseconds();
        long tNs1 = client.GetTimeNanoseconds();
        Assert.True(tUs1 > 0);
        Assert.True(tNs1 > 0);

        using (MpvSoftwareRenderContext render = client.CreateSoftwareRenderContext())
        {
            // Second concurrent render context on same client must be rejected
            Assert.Throws<InvalidOperationException>(() => client.CreateSoftwareRenderContext());

            // Geometry and buffer guards
            var buffer = new byte[64 * 4 * 4];
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                render.Render(0, 4, 16, MpvSoftwarePixelFormat.Bgr0, buffer));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                render.Render(4, 0, 16, MpvSoftwarePixelFormat.Bgr0, buffer));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                render.Render(4, 4, 12, MpvSoftwarePixelFormat.Bgr0, buffer)); // stride < width * 4
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                render.Render(4, 4, 18, MpvSoftwarePixelFormat.Bgr0, buffer)); // stride not 4-byte aligned
            Assert.Throws<ArgumentException>(() =>
                render.Render(4, 4, 16, MpvSoftwarePixelFormat.Bgr0, buffer.AsSpan(0, 32))); // buffer too short
            Assert.Throws<ArgumentException>(() =>
                render.Render(new MpvSoftwareRenderTarget(4, 4, 16, MpvSoftwarePixelFormat.Bgr0, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                render.Render(4, 4, 16, MpvSoftwarePixelFormat.Bgr0, buffer, new MpvRenderFrameOptions { Depth = -1 }));
        }

        // After disposing first context, creating a new render context succeeds
        using MpvSoftwareRenderContext second = client.CreateSoftwareRenderContext();
        Assert.False(second.IsDisposed);
    }

    [Fact]
    public void FailedOpenGlCreation_ReleasesSlotAndAllowsFallbackContext()
    {
        using MpvClient client = CreateLibMpvClient();

        // Resolver returning 0 simulates missing OpenGL context -> libmpv returns Unsupported
        MpvException ex = Assert.Throws<MpvException>(() =>
            client.CreateOpenGlRenderContext(new MpvOpenGlInitOptions(_ => 0)));
        Assert.Equal(MpvError.Unsupported, ex.ErrorCode);

        // Slot and handle ref must have been released cleanly on failure
        using MpvSoftwareRenderContext sw = client.CreateSoftwareRenderContext();
        Assert.False(sw.IsDisposed);
    }

    [Fact]
    public void SoftwareRenderContext_SupportsUpdateCallbackCoalescingAndReverseDisposeOrder()
    {
        MpvClient client = CreateLibMpvClient();
        MpvSoftwareRenderContext render = client.CreateSoftwareRenderContext();

        // Direct update callback fires immediately on registration
        int directCalls = 0;
        render.SetUpdateCallback(() => Interlocked.Increment(ref directCalls));
        Assert.True(Volatile.Read(ref directCalls) >= 1);

        // Dispatcher-backed update callback posts asynchronously and coalesces
        var dispatcher = new RecordingDispatcher();
        int dispatchedCalls = 0;
        render.SetUpdateCallback(dispatcher, () => Interlocked.Increment(ref dispatchedCalls));
        Assert.Equal(0, Volatile.Read(ref dispatchedCalls));
        Assert.Equal(1, dispatcher.PendingCount);

        dispatcher.RunAll();
        Assert.Equal(1, Volatile.Read(ref dispatchedCalls));

        // Clear callback
        render.SetUpdateCallback(null);

        // Next frame info and idle render / skip / report swap
        Assert.True(render.TryGetNextFrameInfo(out MpvRenderFrameInfo frameInfo));
        Assert.False(frameInfo.HasFrame);

        _ = render.Update();
        byte[] buffer = new byte[16 * 4 * 16];
        render.Render(16, 16, 16 * 4, MpvSoftwarePixelFormat.Bgr0, buffer, new MpvRenderFrameOptions { DisableTargetTimeBlocking = true });
        render.SkipRender(disableTargetTimeBlocking: true);
        render.ReportSwap();

        // Reverse dispose order (simulating ViewModel disposing MpvClient before View disposes MpvRenderContext)
        client.Dispose();
        Assert.True(client.IsDisposed);
        Assert.False(render.IsDisposed);

        render.Dispose();
        render.Dispose(); // idempotent
        Assert.True(render.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => render.Update());
    }

    [Fact]
    public async Task SoftwareRenderContext_RendersRealVideoFrameIntoBgr0Buffer()
    {
        await using MpvClient client = CreateLibMpvClient();
        using var updateSignal = new AutoResetEvent(false);
        using MpvSoftwareRenderContext render = client.CreateSoftwareRenderContext();

        render.SetUpdateCallback(() => updateSignal.Set());

        await client.CommandAsync("loadfile", "av://lavfi:color=c=red:s=64x32:d=2").WaitAsync(TimeSpan.FromSeconds(5));

        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        bool hasFrame = false;
        while (!hasFrame && DateTime.UtcNow < deadline)
        {
            if ((render.Update() & MpvRenderUpdateFlags.Frame) != 0)
            {
                hasFrame = true;
                break;
            }

            updateSignal.WaitOne(TimeSpan.FromMilliseconds(50));
        }

        Assert.True(hasFrame, "Timed out waiting for software renderer frame.");
        Assert.True(render.TryGetNextFrameInfo(out MpvRenderFrameInfo info));
        Assert.True(info.HasFrame);

        const int width = 64;
        const int height = 32;
        const int stride = width * 4;
        byte[] pixels = new byte[stride * height];

        render.Render(
            width,
            height,
            stride,
            MpvSoftwarePixelFormat.Bgr0,
            pixels,
            new MpvRenderFrameOptions { DisableTargetTimeBlocking = true });
        render.ReportSwap();

        // Sample center pixel in bgr0 format: B ~ 0, G ~ 0, R ~ 255
        int centerOffset = (height / 2) * stride + (width / 2) * 4;
        byte b = pixels[centerOffset + 0];
        byte g = pixels[centerOffset + 1];
        byte r = pixels[centerOffset + 2];

        Assert.True(r > 200, $"Expected red channel > 200, got R={r}, G={g}, B={b}.");
        Assert.True(g < 30, $"Expected green channel < 30, got R={r}, G={g}, B={b}.");
        Assert.True(b < 30, $"Expected blue channel < 30, got R={r}, G={g}, B={b}.");
    }

    private static MpvClient CreateLibMpvClient() =>
        MpvClient.CreateAndInitialize(
            new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Wakeup },
            c =>
            {
                c.SetOption("vo", "libmpv");
                c.SetOption("ao", "null");
            });

    private sealed class RecordingDispatcher : IMpvEventDispatcher
    {
        private readonly ConcurrentQueue<Action> _queue = new();

        public int PendingCount => _queue.Count;

        public bool TryPost(Action callback)
        {
            _queue.Enqueue(callback);
            return true;
        }

        public void RunAll()
        {
            while (_queue.TryDequeue(out Action? callback))
                callback();
        }
    }
}
