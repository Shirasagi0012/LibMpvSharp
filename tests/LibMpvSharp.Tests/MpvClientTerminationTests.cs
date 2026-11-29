using System.Threading.Channels;

namespace LibMpvSharp.Tests;

public sealed class MpvClientTerminationTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task PublishedPumpFaultWinsAgainstReplyCancellationAndSubmissionFailureBeforeCleanup()
    {
        var dispatcher = new QueuedTestDispatcher(throwOnPost: false);
        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient(options: new() { EventDispatcher = dispatcher });
        using var cancellation = new CancellationTokenSource();

        Task<double> earlyReply = client.GetPropertyDoubleAsync("volume");
        await dispatcher.RunUntilAsync(earlyReply);
        Task<double> lateReply = client.GetPropertyDoubleAsync("volume");
        Task<double> canceled = client.GetPropertyDoubleAsync("volume", cancellation.Token);
        var dispatcherFailure = new InvalidOperationException("dispatcher failed");
        Task submission = client.SubmitAsyncRequest(new PendingVoidMpvRequest(), _ =>
        {
            // Run the wakeup's fault publication separately from its deferred close.
            client.RecordPumpFault(dispatcherFailure);
            cancellation.Cancel();
            return (int)MpvError.InvalidParameter;
        }, default, false, "test");
        await dispatcher.RunUntilAsync(lateReply);

        Assert.True(await earlyReply >= 0);
        Assert.All(new Task[] { lateReply, canceled, submission }, task =>
        {
            Assert.True(task.IsFaulted);
            var failure = Assert.IsType<InvalidOperationException>(task.Exception.InnerException);
            Assert.Same(dispatcherFailure, failure.InnerException);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FirstPostFailureRemainsObservableAfterTheConnectionCloses(bool throwOnPost)
    {
        var dispatcher = new QueuedTestDispatcher(throwOnPost);
        dispatcher.RejectFurtherPosts();
        await using MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient(options: new() { EventDispatcher = dispatcher });

        var fault = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPropertyDoubleAsync("volume").WaitAsync(Timeout));
        await client.DisposeAsync().AsTask().WaitAsync(Timeout);
        Assert.True(client.IsDisposed);
        var late = Assert.Throws<InvalidOperationException>(() => client.ObserveProperty("volume", _ => { }));
        Assert.Same(fault.InnerException, late.InnerException);
        Assert.NotNull(late.InnerException);
        var read = Assert.Throws<InvalidOperationException>(() => client.TryGetPropertyDouble("volume", out _));
        Assert.Same(fault.InnerException, read.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FaultDetachesAnActiveHookAndFailsPendingWorkBeforeCallingUserCode(bool throwOnPost)
    {
        var dispatcher = new QueuedTestDispatcher(throwOnPost);
        await using MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient(options: new() { EventDispatcher = dispatcher });
        await using MpvClient sibling = player.CreateClient();
        string name = client.ClientName;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sibling.FileLoaded += (_, _) => loaded.TrySetResult();
        client.AddHook("on_load", _ =>
        {
            entered.TrySetResult();
            return release.Task;
        });

        try
        {
            await sibling.CommandAsync("loadfile", "av://lavfi:color=c=blue:s=32x32:d=1").WaitAsync(Timeout);
            await dispatcher.RunUntilAsync(entered.Task);
            // Hold an accepted request without a native reply so the only possible completion is termination.
            Task pending = client.SubmitAsyncRequest(new PendingVoidMpvRequest(), _ => 0, default, false, "test");
            var diagnostic = new TaskCompletionSource<(Exception Error, bool Failed, bool Closing, Exception? NewCall)>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            client.UnhandledEventException += (_, e) =>
            {
                Exception? newCall = Record.Exception(() => client.AddHook("on_load", _ => { }));
                diagnostic.TrySetResult((e.Exception, pending.IsFaulted, client.IsDisposed, newCall));
            };

            dispatcher.RejectFurtherPosts();
            sibling.Command("script-message-to", name, "wake");
            var observed = await diagnostic.Task.WaitAsync(Timeout);
            Assert.True(observed.Failed);
            Assert.True(observed.Closing);
            Assert.Same(observed.Error, Assert.IsType<InvalidOperationException>(observed.NewCall).InnerException);
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => pending);
            Assert.Same(observed.Error, failure.InnerException);
            await loaded.Task.WaitAsync(Timeout);
            Assert.False(sibling.IsDisposed);
            Assert.True(await sibling.GetPropertyDoubleAsync("volume").WaitAsync(Timeout) >= 0);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeShutdownDeliversNotificationsThenClosesWithItsOriginalCause(bool closeInShutdownHandler)
    {
        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        Task pending = client.SubmitAsyncRequest(new PendingVoidMpvRequest(), _ => 0, default, false, "test");
        var notifications = new List<string>();
        bool pendingFailed = false;
        Exception? inHandler = null;
        client.Shutdown += (_, _) =>
        {
            notifications.Add("typed");
            pendingFailed = pending.IsFaulted;
            inHandler = Record.Exception(() => client.ObserveProperty("volume", _ => { }));
            if (closeInShutdownHandler)
                _ = client.DisposeAsync();
        };
        client.EventReceived += (_, e) =>
        {
            if (e.EventId == MpvEventId.Shutdown)
                notifications.Add("raw");
        };
        client.Command("quit");
        using var timeout = new CancellationTokenSource(Timeout);
        while (notifications.Count == 0)
        {
            client.DrainEvents();
            if (notifications.Count == 0)
                await Task.Delay(5, timeout.Token);
        }

        Assert.Equal(closeInShutdownHandler ? ["typed"] : new[] { "typed", "raw" }, notifications);
        Assert.True(client.IsDisposed);
        Assert.True(pendingFailed);
        var reason = Assert.IsType<InvalidOperationException>(inHandler);
        var inFlight = await Assert.ThrowsAsync<InvalidOperationException>(() => pending);
        Assert.Equal(reason.Message, inFlight.Message);
        await client.DisposeAsync().AsTask().WaitAsync(Timeout);
        var later = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPropertyDoubleAsync("volume").WaitAsync(Timeout));
        Assert.Equal(reason.Message, later.Message);
        var read = Assert.Throws<InvalidOperationException>(() => client.TryGetPropertyDouble("time-pos", out _));
        Assert.Equal(reason.Message, read.Message);
    }

    [Fact]
    public async Task ExplicitCloseRejectsPendingRequestsAndLaterRegistrationsAsDisposed()
    {
        await using MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        Task pending = client.GetPropertyDoubleAsync("volume");
        await client.DisposeAsync().AsTask().WaitAsync(Timeout);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => pending);
        Assert.Throws<ObjectDisposedException>(() => client.ObserveProperty("volume", _ => { }));
        Assert.Throws<ObjectDisposedException>(() => client.TryGetPropertyDouble("time-pos", out _));
        Assert.Throws<ObjectDisposedException>(() => client.AddHook("on_load", _ => { }));
    }
}

internal sealed class QueuedTestDispatcher(bool throwOnPost) : IMpvEventDispatcher
{
    private readonly Channel<Action> _queue = Channel.CreateUnbounded<Action>();
    public bool TryPost(Action callback)
    {
        if (_queue.Writer.TryWrite(callback))
            return true;
        if (throwOnPost)
            throw new InvalidOperationException("dispatcher failed");
        return false;
    }

    internal async Task RunUntilAsync(Task signal)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!signal.IsCompleted)
        {
            var callback = await _queue.Reader.ReadAsync(timeout.Token);
            callback();
        }
    }

    internal void RejectFurtherPosts()
    {
        _queue.Writer.TryComplete();
        while (_queue.Reader.TryRead(out Action? callback))
            callback();
    }
}
