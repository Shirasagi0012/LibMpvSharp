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
        var validLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        client.EndFile += (_, e) =>
        {
            if (e.Reason == MpvEndFileReason.Error)
                errorEndFile.TrySetResult(e);
        };
        client.FileLoaded += (_, _) => validLoaded.TrySetResult();

        await client.CommandAsync("loadfile", "memwav://missing.wav").WaitAsync(TimeSpan.FromSeconds(5));
        MpvEndFileEventArgs errArgs = await errorEndFile.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(MpvEndFileReason.Error, errArgs.Reason);

        // Valid in-memory WAV opens and decodes with exact sample rate
        await client.CommandAsync("loadfile", "memwav://valid.wav").WaitAsync(TimeSpan.FromSeconds(5));
        await validLoaded.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("memwav://valid.wav", openedUri);
        Assert.Equal(8000L, await client.GetPropertyInt64Async("audio-params/samplerate").WaitAsync(TimeSpan.FromSeconds(5)));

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

        public long Read(Span<byte> buffer)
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
