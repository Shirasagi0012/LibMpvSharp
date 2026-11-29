using System.Collections.Concurrent;

namespace LibMpvSharp.Tests;

public sealed class MpvRenderContextTests
{
    [Fact]
    public void ValidationAndLifecycleGuards_WorkAsExpected()
    {
        Assert.Throws<ArgumentNullException>(() => new MpvOpenGlInitOptions(null!));
        Assert.Throws<ArgumentException>(() => new MpvD3d11InitOptions(0));

        using MpvPlayer player = TestPlayer.Create("libmpv");
        using MpvClient client = player.CreateClient();
        long tUs1 = client.GetTimeMicroseconds();
        long tNs1 = client.GetTimeNanoseconds();
        Assert.True(tUs1 > 0);
        Assert.True(tNs1 > 0);

        using (MpvSoftwareRenderContext render = player.CreateSoftwareRenderContext())
        {
            // Second concurrent render context on the same player must be rejected
            Assert.Throws<InvalidOperationException>(() => player.CreateSoftwareRenderContext());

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
        using MpvSoftwareRenderContext second = player.CreateSoftwareRenderContext();
        Assert.False(second.IsDisposed);
    }

    [Fact]
    public void FailedOpenGlCreation_ReleasesSlotAndAllowsFallbackContext()
    {
        using MpvPlayer player = TestPlayer.Create("libmpv");

        // Resolver returning 0 simulates missing OpenGL context -> libmpv returns Unsupported
        MpvException ex = Assert.Throws<MpvException>(() =>
            player.CreateOpenGlRenderContext(new MpvOpenGlInitOptions(_ => 0)));
        Assert.Equal(MpvError.Unsupported, ex.ErrorCode);

        // Slot and handle ref must have been released cleanly on failure
        using MpvSoftwareRenderContext sw = player.CreateSoftwareRenderContext();
        Assert.False(sw.IsDisposed);
    }

    [Fact]
    public async Task SoftwareRenderContextSurvivesClientDisposalAndPreventsPlayerClosure()
    {
        using MpvPlayer player = TestPlayer.Create("libmpv");
        using MpvClient client = player.CreateClient();
        using MpvSoftwareRenderContext render = player.CreateSoftwareRenderContext();

        using var signal = new AutoResetEvent(false);
        render.SetUpdateSignal(signal);
        Assert.True(signal.WaitOne(0));

        // Dispatcher-backed update callback posts asynchronously and coalesces
        var dispatcher = new RecordingDispatcher();
        int dispatchedCalls = 0;
        var registration = render.SetUpdateCallback(dispatcher, () => Interlocked.Increment(ref dispatchedCalls));
        await dispatcher.Posted.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, Volatile.Read(ref dispatchedCalls));
        Assert.Equal(1, dispatcher.PendingCount);

        dispatcher.RunAll();
        Assert.Equal(1, Volatile.Read(ref dispatchedCalls));

        // Clear callback
        render.SetUpdateSignal(null);
        await registration.WaitAsync(TimeSpan.FromSeconds(5));

        // Next frame info and idle render / skip / report swap
        Assert.True(render.TryGetNextFrameInfo(out MpvRenderFrameInfo frameInfo));
        Assert.False(frameInfo.HasFrame);
        Assert.Equal(0, frameInfo.TargetTimeMicroseconds);

        _ = render.Update();
        byte[] buffer = new byte[16 * 4 * 16];
        render.Render(16, 16, 16 * 4, MpvSoftwarePixelFormat.Bgr0, buffer, new MpvRenderFrameOptions { DisableTargetTimeBlocking = true });
        render.SkipRender(disableTargetTimeBlocking: true);
        render.ReportSwap();

        client.Dispose();
        Assert.True(client.IsDisposed);
        Assert.False(render.IsDisposed);
        Assert.Throws<InvalidOperationException>(player.Dispose);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            player.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(player.IsDisposed);
        _ = render.Update();

        render.Dispose();
        render.Dispose(); // idempotent
        Assert.True(render.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => render.Update());
        await player.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(player.IsDisposed);
    }

    [Fact]
    public async Task PendingRendererCreationPreventsCloseAndFailureReleasesItsSlot()
    {
        using MpvPlayer player = TestPlayer.Create("libmpv");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var releaseResolver = new ManualResetEventSlim();
        Task creation = Task.Run(() =>
        {
            var options = new MpvOpenGlInitOptions(_ =>
            {
                entered.TrySetResult();
                releaseResolver.Wait(TimeSpan.FromSeconds(10));
                return 0;
            });
            MpvException error = Assert.Throws<MpvException>(() => player.CreateOpenGlRenderContext(options));
            Assert.Equal(MpvError.Unsupported, error.ErrorCode);
        });

        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Task.Run(player.Dispose).WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.False(player.IsDisposed);
        }
        finally
        {
            releaseResolver.Set();
            await creation.WaitAsync(TimeSpan.FromSeconds(5));
        }

        using var replacement = player.CreateSoftwareRenderContext();
        Assert.False(replacement.IsDisposed);
    }

    [Fact]
    public async Task SoftwareRenderContext_RendersRealVideoFrameIntoBgr0Buffer()
    {
        await using MpvPlayer player = TestPlayer.Create("libmpv");
        await using MpvClient client = player.CreateClient();
        using var updateSignal = new AutoResetEvent(false);
        using MpvSoftwareRenderContext render = player.CreateSoftwareRenderContext();

        render.SetUpdateSignal(updateSignal);

        long loadStartUs = client.GetTimeMicroseconds();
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
        Assert.InRange(info.TargetTimeMicroseconds, loadStartUs, client.GetTimeMicroseconds() + 1_000_000);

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

    [Fact]
    public async Task ReplacingQueuedUpdatesSuppressesTheOldCallback()
    {
        using var player = TestPlayer.Create("libmpv");
        using var render = player.CreateSoftwareRenderContext();
        var dispatcher = new RecordingDispatcher();
        int calls = 0;
        var registration = render.SetUpdateCallback(dispatcher, () => calls++);
        await dispatcher.Posted.WaitAsync(TimeSpan.FromSeconds(5));

        using var replacement = new AutoResetEvent(false);
        render.SetUpdateSignal(replacement);
        await registration.WaitAsync(TimeSpan.FromSeconds(5));
        dispatcher.RunAll();
        Assert.Equal(0, calls);
        Assert.True(replacement.WaitOne(0));
        render.SetUpdateSignal(null);
    }

    [Fact]
    public async Task DispatchAndCallbackFailuresFaultTheirRegistrations()
    {
        using var player = TestPlayer.Create("libmpv");
        using var render = player.CreateSoftwareRenderContext();
        var rejection = render.SetUpdateCallback(new DelegateDispatcher(_ => false), () => { });
        await Assert.ThrowsAsync<InvalidOperationException>(() => rejection.WaitAsync(TimeSpan.FromSeconds(5)));

        var failure = new FormatException("render notification");
        Task failedPost;
        try
        {
            s_registering = true;
            failedPost = render.SetUpdateCallback(new DelegateDispatcher(_ =>
            {
                Assert.False(s_registering);
                throw failure;
            }), () => { });
        }
        finally { s_registering = false; }
        Assert.Same(failure, await Assert.ThrowsAsync<FormatException>(() => failedPost.WaitAsync(TimeSpan.FromSeconds(5))));

        var callback = render.SetUpdateCallback(ThreadPoolMpvEventDispatcher.Shared, () =>
        {
            render.SetUpdateSignal(null);
            throw failure;
        });
        Assert.Same(failure, await Assert.ThrowsAsync<FormatException>(() => callback.WaitAsync(TimeSpan.FromSeconds(5))));
    }

    [Fact]
    public async Task ClearingDuringDispatchPreservesTheDispatchFailure()
    {
        using var player = TestPlayer.Create("libmpv");
        using var render = player.CreateSoftwareRenderContext();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var failure = new FormatException("dispatch failed");
        var registration = render.SetUpdateCallback(new DelegateDispatcher(_ =>
        {
            entered.SetResult();
            release.Wait(TimeSpan.FromSeconds(5));
            throw failure;
        }), () => { });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            render.SetUpdateSignal(null);
            Assert.False(registration.IsCompleted);
        }
        finally { release.Set(); }
        Assert.Same(failure, await Assert.ThrowsAsync<FormatException>(() => registration.WaitAsync(TimeSpan.FromSeconds(5))));
    }

    [Fact]
    public async Task AdvancedControlWorkerServicesUpdatesWhileVideoIsPaused()
    {
        using var player = TestPlayer.Create("libmpv");
        using var client = player.CreateClient();
        using var wake = new AutoResetEvent(false);
        using var stop = new CancellationTokenSource();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var redFrame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = Task.Factory.StartNew(() =>
        {
            using var render = player.CreateSoftwareRenderContext(new() { AdvancedControl = true });
            render.SetUpdateSignal(wake);
            ready.SetResult();
            var pixels = new byte[16 * 16 * 4];
            while (true)
            {
                wake.WaitOne();
                if (stop.IsCancellationRequested) return;
                if ((render.Update() & MpvRenderUpdateFlags.Frame) == 0) continue;
                render.Render(16, 16, 16 * 4, MpvSoftwarePixelFormat.Bgr0, pixels,
                    new() { DisableTargetTimeBlocking = true });
                if (pixels[2] > 200 && pixels[1] < 30) redFrame.TrySetResult();
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        try
        {
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
            client.SetProperty("pause", true);
            await client.CommandAsync("loadfile", "av://lavfi:color=c=red:s=16x16:d=2").WaitAsync(TimeSpan.FromSeconds(5));
            await redFrame.Task.WaitAsync(TimeSpan.FromSeconds(5));
            // With advanced control, vo-passes dispatches a render-thread request even for
            // the software backend, which has no performance data. Update must service it.
            Assert.False(await Task.Run(() => client.TryGetPropertyNode("vo-passes", out _)).WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            stop.Cancel();
            wake.Set();
            await worker.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task AdvancedControlOwnerCanReleaseAfterDispatcherRejectsTheInitialUpdate()
    {
        using var player = TestPlayer.Create("libmpv");
        var owner = Task.Factory.StartNew(() =>
        {
            using var render = player.CreateSoftwareRenderContext(new() { AdvancedControl = true });
            var registration = render.SetUpdateCallback(new DelegateDispatcher(_ => false), () => render.Update());
            // Observe the rejected startup wake and unwind on the owning render thread.
            registration.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => owner.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Contains("dispatcher rejected", error.Message);
        using var replacement = player.CreateSoftwareRenderContext();
        replacement.Update();
    }

    [ThreadStatic] private static bool s_registering;

    private sealed class DelegateDispatcher(Func<Action, bool> post) : IMpvEventDispatcher
    {
        public bool TryPost(Action callback) => post(callback);
    }

    [Fact]
    public async Task DispatchedUpdates_SerializeConcurrentNotificationsAndDeliverTrailingUpdate()
    {
        int active = 0;
        int maxActive = 0;
        int runs = 0;
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var allowFirstFinish = new ManualResetEventSlim(false);
        var secondCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var state = new MpvRenderContext.DispatchedUpdates(ThreadPoolMpvEventDispatcher.Shared,
            () =>
            {
                int current = Interlocked.Increment(ref active);
                while (true)
                {
                    int observedMax = Volatile.Read(ref maxActive);
                    if (current <= observedMax || Interlocked.CompareExchange(ref maxActive, current, observedMax) == observedMax)
                        break;
                }

                try
                {
                    int runNumber = Interlocked.Increment(ref runs);
                    if (runNumber == 1)
                    {
                        firstEntered.TrySetResult();
                        allowFirstFinish.Wait(TimeSpan.FromSeconds(5));
                    }
                    else if (runNumber == 2)
                    {
                        secondCompleted.TrySetResult();
                    }
                }
                finally
                {
                    Interlocked.Decrement(ref active);
                }
            });

        // First notification starts run #1
        state.Notify();
        await firstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Burst of notifications while run #1 is still executing: must NOT overlap, must coalesce into run #2
        for (int i = 0; i < 16; i++)
            state.Notify();

        await Task.Delay(30);
        Assert.Equal(1, Volatile.Read(ref maxActive));
        Assert.Equal(1, Volatile.Read(ref runs));

        allowFirstFinish.Set();
        await secondCompleted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, Volatile.Read(ref maxActive));
        Assert.Equal(2, Volatile.Read(ref runs));
    }

    [Fact]
    public async Task RenderContext_ConcurrentDisposeWaitsForInFlightCallsAndRejectsNewCalls()
    {
        await using MpvPlayer player = TestPlayer.Create("libmpv");
        MpvSoftwareRenderContext render = player.CreateSoftwareRenderContext();

        const int width = 16;
        const int height = 16;
        const int stride = width * 4;
        byte[] buffer = new byte[stride * height];
        var workerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int completedIterations = 0;
        int disposedRejections = 0;

        Task worker = Task.Run(() =>
        {
            while (true)
            {
                try
                {
                    _ = render.Update();
                    render.Render(width, height, stride, MpvSoftwarePixelFormat.Bgr0, buffer, new MpvRenderFrameOptions { DisableTargetTimeBlocking = true });
                    if (Interlocked.Increment(ref completedIterations) == 3)
                        workerStarted.TrySetResult();
                }
                catch (ObjectDisposedException)
                {
                    Interlocked.Increment(ref disposedRejections);
                    break;
                }
            }
        });

        await workerStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        render.Dispose();
        render.Dispose(); // idempotent

        await worker.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(Volatile.Read(ref completedIterations) >= 3);
        Assert.Equal(1, Volatile.Read(ref disposedRejections));
        Assert.Throws<ObjectDisposedException>(() => render.Update());
        Assert.Throws<ObjectDisposedException>(() => render.SkipRender(disableTargetTimeBlocking: true));
    }

    [Fact]
    public unsafe void SoftwareRenderContext_ValidatesBufferAlignmentAndRgb24Stride()
    {
        using MpvPlayer player = TestPlayer.Create("libmpv");
        using MpvSoftwareRenderContext render = player.CreateSoftwareRenderContext();

        // Allocate extra byte so we can intentionally construct a non-4-byte-aligned Span/pointer
        byte[] raw = new byte[16 * 4 * 8 + 8];
        fixed (byte* basePtr = raw)
        {
            int unalignedOffset = ((nuint)basePtr & 3) == 0 ? 1 : 0;
            int alignedOffset = (int)((4 - ((nuint)basePtr & 3)) & 3);

            // 32-bit format rejects unaligned Span slice and unaligned pointer
            Assert.Throws<ArgumentException>(() =>
                render.Render(8, 8, 8 * 4, MpvSoftwarePixelFormat.Bgr0, raw.AsSpan(unalignedOffset, 8 * 4 * 8)));

            nint unalignedPtr = (nint)(basePtr + unalignedOffset);
            Assert.Throws<ArgumentException>(() =>
                render.Render(new MpvSoftwareRenderTarget(8, 8, 8 * 4, MpvSoftwarePixelFormat.Bgr0, unalignedPtr)));

            // Aligned 32-bit buffer succeeds
            render.Render(8, 8, 8 * 4, MpvSoftwarePixelFormat.Bgr0, raw.AsSpan(alignedOffset, 8 * 4 * 8),
                new MpvRenderFrameOptions { DisableTargetTimeBlocking = true });

            // Rgb24 rejects stride not divisible by 3 (e.g. 25 for width 8 -> 24 min, 25 % 3 != 0)
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                render.Render(8, 8, 25, MpvSoftwarePixelFormat.Rgb24, raw.AsSpan(unalignedOffset, 25 * 8)));

            // Rgb24 allows 1-byte start address alignment with stride divisible by 3
            render.Render(8, 8, 24, MpvSoftwarePixelFormat.Rgb24, raw.AsSpan(unalignedOffset, 24 * 8),
                new MpvRenderFrameOptions { DisableTargetTimeBlocking = true });
        }
    }

    private sealed class RecordingDispatcher : IMpvEventDispatcher
    {
        private readonly ConcurrentQueue<Action> _queue = new();
        private readonly TaskCompletionSource _posted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int PendingCount => _queue.Count;
        public Task Posted => _posted.Task;

        public bool TryPost(Action callback)
        {
            _queue.Enqueue(callback);
            _posted.TrySetResult();
            return true;
        }

        public void RunAll()
        {
            while (_queue.TryDequeue(out Action? callback))
                callback();
        }
    }
}
