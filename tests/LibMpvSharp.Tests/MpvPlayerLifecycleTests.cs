using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace LibMpvSharp.Tests;

public sealed class MpvPlayerLifecycleTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public void ConfigurationAppliesBeforeInitializationAndPreservesFactoryExceptions()
    {
        Assert.Throws<InvalidOperationException>(() => default(MpvPlayerConfiguration).SetOption("volume", 10.0));
        using MpvPlayer player = MpvPlayer.Create(configuration =>
        {
            configuration.SetOption("vo", "null");
            configuration.SetOption("ao", "null");
            configuration.SetOption("volume", 62.0);
        });
        using MpvClient client = player.CreateClient();
        Assert.Equal(62.0, client.GetPropertyDouble("volume"), precision: 3);

        var failure = new InvalidOperationException("configuration failed");
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => MpvPlayer.Create(_ => throw failure)));
    }

    [Theory]
    [InlineData(MpvEventPumpMode.Wakeup)]
    [InlineData(MpvEventPumpMode.DedicatedThread)]
    [InlineData(MpvEventPumpMode.Manual)]
    public async Task PlayerAndClientClosureWaitForTheActiveEventHandler(MpvEventPumpMode mode)
    {
        MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient(options: new() { EventPumpMode = mode });
        MpvClient sibling = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        client.ClientMessage += (_, _) =>
        {
            entered.SetResult();
            release.Wait(Timeout + Timeout);
            exited.SetResult();
        };

        try
        {
            Task<double> pending = sibling.GetPropertyDoubleAsync("volume");
            client.Command("script-message-to", client.ClientName, "hold");
            Task reader = mode == MpvEventPumpMode.Manual ? Task.Run(() => client.DrainEvents()) : Task.CompletedTask;
            await entered.Task.WaitAsync(Timeout);

            Task closingClient = client.DisposeAsync().AsTask();
            Task closingPlayer = player.DisposeAsync().AsTask();
            Task closingAgain = player.DisposeAsync().AsTask();
            Task closingClientAgain = client.DisposeAsync().AsTask();
            Assert.False(closingClient.IsCompleted);
            Assert.False(closingPlayer.IsCompleted);
            Assert.False(closingAgain.IsCompleted);
            Assert.False(closingClientAgain.IsCompleted);
            Assert.Throws<ObjectDisposedException>(() => player.CreateClient());

            release.Set();
            await Task.WhenAll(reader, closingClient, closingClientAgain, closingPlayer, closingAgain).WaitAsync(Timeout);
            Assert.True(exited.Task.IsCompletedSuccessfully);
            Assert.True(sibling.IsDisposed);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => pending.WaitAsync(Timeout));
        }
        finally
        {
            release.Set();
            await player.DisposeAsync().AsTask().WaitAsync(Timeout);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallbackCanInitiateAsynchronousClosure(bool closePlayer)
    {
        await using MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient();
        await using MpvClient sibling = player.CreateClient();
        var initiated = new TaskCompletionSource<(Exception? SyncError, Task Closed)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        client.ClientMessage += (_, _) =>
        {
            Exception? syncError = closePlayer ? Record.Exception(player.Dispose) : Record.Exception(client.Dispose);
            Task closed = closePlayer ? player.DisposeAsync().AsTask() : client.DisposeAsync().AsTask();
            initiated.SetResult((syncError, closed));
        };

        client.Command("script-message-to", client.ClientName, "close");
        var (syncError, closed) = await initiated.Task.WaitAsync(Timeout);
        Assert.IsType<InvalidOperationException>(syncError);
        await closed.WaitAsync(Timeout);
        Assert.True(client.IsDisposed);
        if (closePlayer)
            Assert.True(sibling.IsDisposed);
        else
            Assert.True(sibling.TryGetPropertyDouble("volume", out _));
    }

    [Fact]
    public async Task PlayerCanCloseWhenTheDispatcherNeverRunsItsQueuedWork()
    {
        var dispatcher = new QueuedDispatcher();
        MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient(options: new() { EventDispatcher = dispatcher });
        int delivered = 0;
        client.EventReceived += (_, _) => delivered++;
        Task<double> pending = client.GetPropertyDoubleAsync("volume");
        Action queued = await dispatcher.Posted.Task.WaitAsync(Timeout);

        await player.DisposeAsync().AsTask().WaitAsync(Timeout);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => pending.WaitAsync(Timeout));
        queued();
        Assert.Equal(0, delivered);
    }

    [Fact]
    public async Task AClientCreatedDuringCloseIsEitherClosedWithItsPlayerOrRejected()
    {
        MpvPlayer player = TestPlayer.Create();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<MpvClient?>[] attempts = Enumerable.Range(0, 8).Select(async i =>
        {
            await start.Task.ConfigureAwait(false);
            try
            {
                return player.CreateClient($"client{i}", new() { EventPumpMode = MpvEventPumpMode.Manual });
            }
            catch (ObjectDisposedException)
            {
                return null;
            }
        }).ToArray();

        Task close = Task.Run(async () =>
        {
            await start.Task;
            await player.DisposeAsync();
        });
        start.SetResult();
        MpvClient?[] clients = await Task.WhenAll(attempts).WaitAsync(Timeout);
        await close.WaitAsync(Timeout);
        foreach (var client in clients)
        {
            if (client is not null)
                Assert.Throws<ObjectDisposedException>(() => client.GetPropertyDouble("volume"));
        }
    }

    [Fact]
    public async Task ForgottenPlayerCancelsAndClosesItsNativeStreamAndReleasesItsProtocolFactory()
    {
        using var reading = new ManualResetEventSlim();
        var streamClosed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var references = CreateForgottenPlayer(reading, streamClosed);
        await Task.Run(() =>
        {
            var elapsed = Stopwatch.StartNew();
            do
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                if (references.All(reference => !reference.IsAlive))
                    return;
                Thread.Yield();
            }
            while (elapsed.Elapsed < Timeout);

            Assert.All(references, reference => Assert.False(reference.IsAlive));
        }).WaitAsync(Timeout + Timeout);

        Assert.True(await streamClosed.Task.WaitAsync(Timeout), "The blocked read must be cancelled before libmpv closes its stream.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] CreateForgottenPlayer(ManualResetEventSlim reading, TaskCompletionSource<bool> streamClosed)
    {
        MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient();
        var factory = new StreamFactory(player, client, reading, streamClosed);
        player.RegisterStreamProtocol("forgotten", factory.Open);
        client.Command("loadfile", "forgotten://active");
        Assert.True(reading.Wait(Timeout), "libmpv did not enter the stream's read callback.");
        Assert.False(streamClosed.Task.IsCompleted);
        return
        [
            new(player, trackResurrection: true),
            new(client),
            new(player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.DedicatedThread })),
            new(player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual })),
            new(factory, trackResurrection: true),
        ];
    }

    private sealed class StreamFactory(MpvPlayer player, MpvClient client, ManualResetEventSlim reading, TaskCompletionSource<bool> closed)
    {
        public Stream? Open(string uri, CancellationToken cancellation) =>
            player.IsDisposed || client.IsDisposed ? null : new ActiveStream(cancellation, reading, closed);
    }

    private sealed class ActiveStream(CancellationToken cancellation, ManualResetEventSlim reading, TaskCompletionSource<bool> closed)
        : MemoryStream
    {
        private volatile bool _readCancelled;

        public override bool CanSeek => false;

        public override int Read(Span<byte> buffer)
        {
            reading.Set();
            _readCancelled = cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
            return 0;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
                closed.TrySetResult(_readCancelled);
        }
    }

    private sealed class QueuedDispatcher : IMpvEventDispatcher
    {
        public TaskCompletionSource<Action> Posted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool TryPost(Action callback)
        {
            Posted.TrySetResult(callback);
            return true;
        }
    }
}
