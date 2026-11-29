using System.Buffers.Binary;
using System.Collections.Concurrent;

namespace LibMpvSharp.Tests;

public sealed class MpvAdvancedFeaturesTests
{
    [Fact]
    public void ApiVersion_ReturnsRuntimeAndBindingVersions()
    {
        Version binding = MpvClient.BindingApiVersion;
        Version runtime = MpvClient.GetClientApiVersion();

        Assert.True(binding >= new Version(2, 0));
        Assert.Equal(binding.Major, runtime.Major);
        Assert.True(runtime >= new Version(2, 0));
    }

    [Fact]
    public void LoadConfigFile_AppliesOptionsAndThrowsOnMissingFile()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"libmpvsharp-{Guid.NewGuid():N}.conf");
        File.WriteAllText(tempFile, "volume=67\nmute=yes\n");

        try
        {
            using MpvClient client = MpvClient.CreateAndInitialize(
                new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Manual },
                c =>
                {
                    c.SetOption("vo", "null");
                    c.SetOption("ao", "null");
                    c.LoadConfigFile(tempFile);
                });

            Assert.Equal(67.0, client.GetPropertyDouble("volume"), precision: 3);
            Assert.True(client.GetPropertyBool("mute"));

            MpvException ex = Assert.Throws<MpvException>(() =>
                client.LoadConfigFile(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.conf")));
            Assert.Equal(MpvError.InvalidParameter, ex.ErrorCode);
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task ChildAndWeakClients_ShareCoreAndEnforceSingleRenderContext()
    {
        using (var uninitialized = new MpvClient(new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Manual }))
        {
            Assert.Throws<InvalidOperationException>(() => uninitialized.CreateClient("child"));
            Assert.Throws<InvalidOperationException>(() => uninitialized.CreateWeakClient("weak"));
        }

        await using MpvClient parent = MpvClient.CreateAndInitialize(
            new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Wakeup },
            c =>
            {
                c.SetOption("vo", "libmpv");
                c.SetOption("ao", "null");
            });

        Assert.False(parent.IsWeakClient);

        await using MpvClient strongChild = parent.CreateClient("inspector");
        await using MpvClient weakChild = parent.CreateWeakClient("watcher");

        Assert.True(strongChild.IsInitialized);
        Assert.False(strongChild.IsWeakClient);
        Assert.StartsWith("inspector", strongChild.ClientName, StringComparison.Ordinal);
        Assert.NotEqual(parent.ClientId, strongChild.ClientId);

        Assert.True(weakChild.IsInitialized);
        Assert.True(weakChild.IsWeakClient);
        Assert.StartsWith("watcher", weakChild.ClientName, StringComparison.Ordinal);

        // Shared core: property changed on parent is observed independently on child
        var childObservedVolume = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
        using IDisposable childSub = weakChild.ObservePropertyDouble("volume", change =>
        {
            if (change.HasValue && Math.Abs(change.Value - 58.0) < 0.001)
                childObservedVolume.TrySetResult(change.Value);
        });

        await parent.SetPropertyAsync("volume", 58.0).WaitAsync(TimeSpan.FromSeconds(5));
        double observed = await childObservedVolume.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(58.0, observed, precision: 3);

        // Single render context per core across parent and child
        using (MpvSoftwareRenderContext render = parent.CreateSoftwareRenderContext())
        {
            Assert.Throws<InvalidOperationException>(() => strongChild.CreateSoftwareRenderContext());
        }

        using MpvSoftwareRenderContext childRender = strongChild.CreateSoftwareRenderContext();
        Assert.False(childRender.IsDisposed);
    }

    [Fact]
    public async Task Hooks_SupportPriorityOrderingAsyncResolutionAndExceptionAutoContinue()
    {
        var executionOrder = new ConcurrentQueue<string>();
        var fileLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unhandledEx = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using MpvClient client = MpvClient.CreateAndInitialize(
            new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Wakeup },
            c =>
            {
                c.SetOption("vo", "null");
                c.SetOption("ao", "null");
            });

        client.FileLoaded += (_, _) => fileLoaded.TrySetResult();
        client.UnhandledEventException += (_, e) => unhandledEx.TrySetResult(e.Exception);

        // Priority 10 runs first: async hook rewrites fake URL to lavfi color generator
        client.AddHook("on_load", async hook =>
        {
            executionOrder.Enqueue($"async:{hook.Name}");
            await Task.Delay(15);
            string url = client.GetPropertyString("stream-open-filename");
            if (url == "fake://redirect")
                client.SetProperty("stream-open-filename", "av://lavfi:color=c=blue:s=32x32:d=1");
        }, priority: 10);

        // Priority 20 runs second: sync hook throws, must still auto-continue so playback proceeds
        client.AddHook("on_load", hook =>
        {
            executionOrder.Enqueue($"sync:{hook.Name}");
            throw new InvalidOperationException("hook error should not hang playback");
        }, priority: 20);

        await client.CommandAsync("loadfile", "fake://redirect").WaitAsync(TimeSpan.FromSeconds(5));

        await fileLoaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Exception captured = await unhandledEx.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.IsType<InvalidOperationException>(captured);
        Assert.Equal(["async:on_load", "sync:on_load"], executionOrder.ToArray());
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(4, 4)]
    [InlineData(0, 0)]
    [InlineData(-1, -1)]
    [InlineData(-2, -1)]
    [InlineData(5, -1)]
    public void CustomStreamRead_OnlyForwardsCountsWithinTheDestination(int reported, int expected)
    {
        using var stream = new ManagedStreamAdapter(new ReportedCountStream(reported), cts: null, leaveOpen: false);
        var instance = new MpvStreamCallbackBridge.StreamInstance(stream);
        Span<byte> destination = stackalloc byte[4];

        Assert.Equal(expected, instance.Read(destination));
    }

    [Fact]
    public async Task StreamProtocol_PlaysInMemoryWavThroughManagedStreamAndCustomStream()
    {
        byte[] wavBytes = CreateSilentWav(sampleRate: 8000, durationMilliseconds: 250);

        await using MpvClient client = MpvClient.CreateAndInitialize(
            new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Wakeup },
            c =>
            {
                c.SetOption("vo", "null");
                c.SetOption("ao", "null");
                c.SetOption("pause", true);
            });

        // 1. Register MemoryStream-backed protocol
        string? openedUri = null;
        client.RegisterStreamProtocol("memwav", uri =>
        {
            openedUri = uri;
            return uri.EndsWith("valid.wav", StringComparison.Ordinal)
                ? new MemoryStream(wavBytes, writable: false)
                : null;
        });

        // Duplicate protocol name must fail with InvalidParameter
        MpvException dupEx = Assert.Throws<MpvException>(() =>
            client.RegisterStreamProtocol("memwav", _ => null));
        Assert.Equal(MpvError.InvalidParameter, dupEx.ErrorCode);

        // Missing stream returns LoadingFailed -> EndFile with Error
        var errorEndFile = new TaskCompletionSource<MpvEndFileEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);

        client.EndFile += (_, e) =>
        {
            if (e.Reason == MpvEndFileReason.Error)
                errorEndFile.TrySetResult(e);
        };

        await client.CommandAsync("loadfile", "memwav://missing.wav").WaitAsync(TimeSpan.FromSeconds(5));
        MpvEndFileEventArgs errArgs = await errorEndFile.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(MpvEndFileReason.Error, errArgs.Reason);

        // Valid in-memory WAV opens and decodes with exact sample rate
        var sampleRate = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var observation = client.ObservePropertyInt64("audio-params/samplerate", change =>
        {
            if (change.TryGetValue(out long rate))
                sampleRate.TrySetResult(rate);
        });
        await client.CommandAsync("loadfile", "memwav://valid.wav").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(8000L, await sampleRate.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("memwav://valid.wav", openedUri);

        // 2. Register low-level IMpvCustomStream protocol and verify Read/Seek/Dispose callbacks
        var customStreamClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var customLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TrackingCustomStream? trackingStream = null;

        client.RegisterCustomStreamProtocol("customwav", _ =>
        {
            trackingStream = new TrackingCustomStream(wavBytes, () => customStreamClosed.TrySetResult());
            return trackingStream;
        });

        client.FileLoaded += (_, _) => customLoaded.TrySetResult();

        await client.CommandAsync("loadfile", "customwav://clip.wav").WaitAsync(TimeSpan.FromSeconds(5));
        await customLoaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await client.CommandAsync("stop").WaitAsync(TimeSpan.FromSeconds(5));
        await customStreamClosed.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.NotNull(trackingStream);
        Assert.True(trackingStream!.ReadCalls > 0);
        Assert.True(trackingStream.SeekCalls > 0);
    }

    [Fact]
    public async Task RequestEvent_RejectsDisablingInternalReservedEventsAndKeepsHooksWorking()
    {
        await using MpvClient client = MpvClient.CreateAndInitialize(
            new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Wakeup },
            c =>
            {
                c.SetOption("vo", "null");
                c.SetOption("ao", "null");
            });

        MpvEventId[] reserved =
        [
            MpvEventId.Shutdown,
            MpvEventId.GetPropertyReply,
            MpvEventId.SetPropertyReply,
            MpvEventId.CommandReply,
            MpvEventId.PropertyChange,
            MpvEventId.Hook,
        ];

        foreach (MpvEventId id in reserved)
            Assert.Throws<ArgumentException>(() => client.RequestEvent(id, enabled: false));

        // Optional events can still be toggled cleanly
        client.RequestEvent(MpvEventId.LogMessage, enabled: false);

        // Hook registered after attempted disable still fires and continues
        var hookFired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.AddHook("on_load", _ => hookFired.TrySetResult());

        await client.CommandAsync("loadfile", "av://lavfi:color=c=green:s=16x16:d=1").WaitAsync(TimeSpan.FromSeconds(5));
        await hookFired.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task StreamProtocol_FailedOpenDoesNotLeakActiveStreamsAndHonorsLeaveOpen()
    {
        await using MpvClient client = MpvClient.CreateAndInitialize(
            new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Wakeup },
            c =>
            {
                c.SetOption("vo", "null");
                c.SetOption("ao", "null");
            });

        int initialActive = MpvStreamCallbackBridge.ActiveStreamCount;
        int customDisposeCount = 0;

        client.RegisterCustomStreamProtocol("brokenproto", uri =>
        {
            return new ThrowingProbeCustomStream(
                throwOnCanSeek: uri.EndsWith("seek", StringComparison.Ordinal),
                onDispose: () => Interlocked.Increment(ref customDisposeCount));
        });

        var nonReadableOwned = new NonReadableTrackingStream();
        var nonReadableBorrowed = new NonReadableTrackingStream();

        client.RegisterStreamProtocol("unreadableowned", _ => nonReadableOwned, leaveOpen: false);
        client.RegisterStreamProtocol("unreadableborrowed", _ => nonReadableBorrowed, leaveOpen: true);

        async Task ExpectLoadErrorAsync(string uri)
        {
            var errTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Handler(object? _, MpvEndFileEventArgs e)
            {
                if (e.Reason == MpvEndFileReason.Error)
                    errTcs.TrySetResult();
            }

            client.EndFile += Handler;
            try
            {
                await client.CommandAsync("loadfile", uri).WaitAsync(TimeSpan.FromSeconds(5));
                await errTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally
            {
                client.EndFile -= Handler;
            }
        }

        await ExpectLoadErrorAsync("brokenproto://seek");
        await ExpectLoadErrorAsync("brokenproto://size");
        await ExpectLoadErrorAsync("unreadableowned://a");
        await ExpectLoadErrorAsync("unreadableborrowed://b");

        Assert.Equal(2, Volatile.Read(ref customDisposeCount));
        Assert.Equal(1, nonReadableOwned.DisposeCount);
        Assert.Equal(0, nonReadableBorrowed.DisposeCount);
        Assert.True(MpvStreamCallbackBridge.ActiveStreamCount <= initialActive);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StreamProtocol_CancelableStreamUnblocksBlockingReadOnStopAndRespectsLeaveOpen(bool leaveOpen)
    {
        await using MpvClient client = MpvClient.CreateAndInitialize(
            new MpvClientOptions { EventPumpMode = MpvEventPumpMode.Wakeup },
            c =>
            {
                c.SetOption("vo", "null");
                c.SetOption("ao", "null");
            });

        var readBlocked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readExited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var endFileTcs = new TaskCompletionSource<MpvEndFileEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        BlockingCancelableStream? openedStream = null;

        client.EndFile += (_, e) => endFileTcs.TrySetResult(e);

        client.RegisterStreamProtocol(
            "blockingproto",
            (_, ct) =>
            {
                openedStream = new BlockingCancelableStream(ct, () => readBlocked.TrySetResult(), () => readExited.TrySetResult());
                return openedStream;
            },
            leaveOpen: leaveOpen);

        await client.CommandAsync("loadfile", "blockingproto://live").WaitAsync(TimeSpan.FromSeconds(5));
        await readBlocked.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Stop must cancel the blocked read and let playback terminate cleanly
        await client.CommandAsync("stop").WaitAsync(TimeSpan.FromSeconds(5));
        await readExited.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await endFileTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Wait briefly for close_fn to finish after EndFile
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        if (!leaveOpen)
        {
            while (openedStream!.DisposeCount == 0 && DateTime.UtcNow < deadline)
                await Task.Delay(10);
            Assert.Equal(1, openedStream.DisposeCount);
        }
        else
        {
            await Task.Delay(50);
            Assert.Equal(0, openedStream!.DisposeCount);
            openedStream.Dispose();
        }
    }

    private sealed class ReportedCountStream(int reported) : MemoryStream
    {
        public override int Read(Span<byte> buffer) => reported;
    }

    private sealed class ThrowingProbeCustomStream(bool throwOnCanSeek, Action onDispose) : IMpvCustomStream
    {
        public bool CanSeek => throwOnCanSeek ? throw new InvalidOperationException("CanSeek failed") : true;
        public long? Size => throw new InvalidOperationException("Size failed");
        public int Read(Span<byte> buffer) => 0;
        public long Seek(long offset) => 0;
        public void Cancel() { }
        public void Dispose() => onDispose();
    }

    private sealed class NonReadableTrackingStream : Stream
    {
        private int _disposeCount;
        public int DisposeCount => Volatile.Read(ref _disposeCount);

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Interlocked.Increment(ref _disposeCount);
            base.Dispose(disposing);
        }
    }

    private sealed class BlockingCancelableStream(CancellationToken ct, Action onReadBlocked, Action onReadExited) : Stream
    {
        private int _disposeCount;
        public int DisposeCount => Volatile.Read(ref _disposeCount);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) =>
            Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            onReadBlocked();
            ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(5));
            onReadExited();
            return 0;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Interlocked.Increment(ref _disposeCount);
            base.Dispose(disposing);
        }
    }

    private static byte[] CreateSilentWav(int sampleRate, int durationMilliseconds)
    {
        const short channels = 1;
        const short bitsPerSample = 16;
        int sampleCount = sampleRate * durationMilliseconds / 1000;
        int dataSize = sampleCount * channels * (bitsPerSample / 8);
        byte[] wav = new byte[44 + dataSize];

        "RIFF"u8.CopyTo(wav.AsSpan(0, 4));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4, 4), 36 + dataSize);
        "WAVE"u8.CopyTo(wav.AsSpan(8, 4));
        "fmt "u8.CopyTo(wav.AsSpan(12, 4));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16, 4), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20, 2), 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22, 2), channels);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28, 4), sampleRate * channels * (bitsPerSample / 8));
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32, 2), (short)(channels * (bitsPerSample / 8)));
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34, 2), bitsPerSample);
        "data"u8.CopyTo(wav.AsSpan(36, 4));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40, 4), dataSize);

        return wav;
    }

    private sealed class TrackingCustomStream(byte[] data, Action onClose) : IMpvCustomStream
    {
        private readonly MemoryStream _inner = new(data, writable: false);
        private int _readCalls;
        private int _seekCalls;

        public int ReadCalls => Volatile.Read(ref _readCalls);
        public int SeekCalls => Volatile.Read(ref _seekCalls);

        public bool CanSeek => true;

        public long? Size => _inner.Length;

        public int Read(Span<byte> buffer)
        {
            Interlocked.Increment(ref _readCalls);
            return _inner.Read(buffer);
        }

        public long Seek(long offset)
        {
            Interlocked.Increment(ref _seekCalls);
            return _inner.Seek(offset, SeekOrigin.Begin);
        }

        public void Cancel()
        {
        }

        public void Dispose()
        {
            _inner.Dispose();
            onClose();
        }
    }
}
