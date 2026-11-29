using System.Collections.Concurrent;

namespace LibMpvSharp.Tests;

public sealed class MpvClientTests
{
    [Fact]
    public void OptionsValidation_RejectsIncompatibleSettings()
    {
        using MpvPlayer player = TestPlayer.Create();
        Assert.Throws<ArgumentException>(() =>
            player.CreateClient(options: new MpvClientOptions
            {
                EventPumpMode = MpvEventPumpMode.Manual,
                EventDispatcher = ThreadPoolMpvEventDispatcher.Shared,
            }));

        Assert.Throws<ArgumentException>(() =>
            player.CreateClient(options: new MpvClientOptions
            {
                EventPumpMode = MpvEventPumpMode.DedicatedThread,
                EventDispatcher = ThreadPoolMpvEventDispatcher.Shared,
            }));

        Assert.Throws<ArgumentException>(() =>
            player.CreateClient(options: new MpvClientOptions
            {
                EventPumpMode = MpvEventPumpMode.Wakeup,
                DedicatedThreadName = "Custom",
            }));
    }

    [Fact]
    public async Task CreatedClientIsReadyAndDisposalRejectsFurtherCalls()
    {
        using MpvPlayer player = TestPlayer.Create();
        MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        Assert.False(client.IsDisposed);
        Assert.NotEmpty(client.ClientName);
        Assert.True(client.ClientId > 0);
        Assert.True(client.DrainEvents() >= 0);

        await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(client.IsDisposed);
        Assert.Throws<ObjectDisposedException>(() => client.GetPropertyDouble("volume"));
        Assert.Throws<ObjectDisposedException>(() => client.DrainEvents());
        client.Dispose();
    }

    [Fact]
    public void EmbeddedNul_IsRejectedBeforeLibmpvCanUseATruncatedString()
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        client.SetProperty("force-media-title", "original");

        Assert.Throws<ArgumentException>(() => client.SetProperty("force-media-title\0suffix", "changed"));
        Assert.Throws<ArgumentException>(() => client.SetProperty("force-media-title", "changed\0suffix"));
        Assert.Throws<ArgumentException>(() => client.Command("set", "force-media-title", "changed\0suffix"));
        Assert.Equal("original", client.GetPropertyString("force-media-title"));

        Assert.Throws<ArgumentException>(() => player.RegisterStreamProtocol("teststream\0suffix", _ => null));
        player.RegisterStreamProtocol("teststream", _ => null);
    }

    [Fact]
    public void Client_SupportsSyncPropertiesTryGetAndCommands()
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });

        // DrainEvents in Wakeup mode should throw, while Manual works
        Assert.True(client.DrainEvents() >= 0);

        // Sync properties across bool / long / double / string / OSD string / MpvNode
        client.SetProperty("pause", true);
        Assert.True(client.GetPropertyBool("pause"));
        Assert.True(client.TryGetPropertyBool("pause", out bool paused) && paused);

        client.SetProperty("volume", 63.5);
        Assert.Equal(63.5, client.GetPropertyDouble("volume"), precision: 3);
        Assert.True(client.TryGetPropertyDouble("volume", out double vol) && Math.Abs(vol - 63.5) < 0.001);

        client.SetProperty("sub-delay", 2L);
        Assert.Equal(2L, client.GetPropertyInt64("sub-delay"));

        client.SetProperty("force-media-title", "hello mpv");
        Assert.Equal("hello mpv", client.GetPropertyString("force-media-title"));
        Assert.True(client.TryGetPropertyString("force-media-title", out string? greeting) && greeting == "hello mpv");

        Assert.True(client.TryGetPropertyOsdString("volume", out string? osdVol) && !string.IsNullOrEmpty(osdVol));

        MpvNode customNode = MpvNode.FromMap(new Dictionary<string, MpvNode>
        {
            ["key"] = "value",
            ["nums"] = MpvNode.FromArray(1, 2, 3),
        });
        client.SetProperty("user-data/payload", customNode);
        Assert.Equal(customNode, client.GetPropertyNode("user-data/payload"));
        Assert.True(client.TryGetPropertyNode("user-data/payload", out MpvNode? readNode) && customNode.Equals(readNode));
        var wrongFormat = Assert.Throws<MpvException>(() => client.TryGetPropertyBool("user-data/payload", out _));
        Assert.Equal(MpvError.PropertyFormat, wrongFormat.ErrorCode);

        client.DeleteProperty("user-data/payload");
        Assert.False(client.TryGetPropertyNode("user-data/payload", out _));

        // Unavailable / non-existent property returns false in TryGet, throws MpvException in Get
        Assert.False(client.TryGetPropertyDouble("time-pos", out _));
        Assert.False(client.TryGetPropertyDouble("definitely-not-a-property", out _));

        MpvException notFound = Assert.Throws<MpvException>(() => client.GetPropertyDouble("definitely-not-a-property"));
        Assert.Equal(MpvError.PropertyNotFound, notFound.ErrorCode);
        Assert.NotNull(notFound.NativeErrorMessage);
        Assert.NotEmpty(notFound.NativeErrorMessage);
        Assert.Contains(notFound.NativeErrorMessage, notFound.Message);
        Assert.Contains("definitely-not-a-property", notFound.Message);

        // Sync commands: Command, CommandString, CommandWithResult, CommandNode
        client.Command("set", "volume", "72");
        Assert.Equal(72.0, client.GetPropertyDouble("volume"), precision: 3);

        client.CommandString("set volume 80");
        Assert.Equal(80.0, client.GetPropertyDouble("volume"), precision: 3);

        MpvNode expanded = client.CommandWithResult("expand-text", "vol=${volume}");
        Assert.Equal(MpvNodeKind.String, expanded.Kind);
        Assert.StartsWith("vol=80", expanded.AsString(), StringComparison.Ordinal);

        MpvNode namedCmd = MpvNode.FromMap(new Dictionary<string, MpvNode>
        {
            ["_name"] = "expand-text",
            ["text"] = "paused=${pause}",
        });
        MpvNode namedResult = client.CommandNode(namedCmd);
        Assert.Equal("paused=yes", namedResult.AsString());
    }

    [Fact]
    public async Task AsyncPropertiesAndCommands_WorkEndToEndWithWakeupPump()
    {
        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Wakeup });

        Assert.Throws<InvalidOperationException>(() => client.DrainEvents());

        await client.SetPropertyAsync("pause", true).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(await client.GetPropertyBoolAsync("pause").WaitAsync(TimeSpan.FromSeconds(5)));

        await client.SetPropertyAsync("volume", 51.25).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(51.25, await client.GetPropertyDoubleAsync("volume").WaitAsync(TimeSpan.FromSeconds(5)), precision: 3);

        await client.SetPropertyAsync("sub-delay", 3L).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3L, await client.GetPropertyInt64Async("sub-delay").WaitAsync(TimeSpan.FromSeconds(5)));

        await client.SetPropertyAsync("force-media-title", "ok-async").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("ok-async", await client.GetPropertyStringAsync("force-media-title").WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.NotEmpty(await client.GetPropertyOsdStringAsync("volume").WaitAsync(TimeSpan.FromSeconds(5)));

        MpvNode node = MpvNode.FromArray("x", 10L, true, 2.5);
        await client.SetPropertyAsync("user-data/async-node", node).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(node, await client.GetPropertyNodeAsync("user-data/async-node").WaitAsync(TimeSpan.FromSeconds(5)));

        await client.CommandAsync("set", "volume", "44").WaitAsync(TimeSpan.FromSeconds(5));
        MpvNode cmdResult = await client.CommandWithResultAsync("expand-text", "v=${volume}").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.StartsWith("v=44", cmdResult.AsString(), StringComparison.Ordinal);

        MpvNode nodeCmdResult = await client.CommandNodeAsync(MpvNode.FromMap(new Dictionary<string, MpvNode>
        {
            ["_name"] = "expand-text",
            ["text"] = "hello=${force-media-title}",
        })).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("hello=ok-async", nodeCmdResult.AsString());

        MpvException ex = await Assert.ThrowsAsync<MpvException>(
            () => client.GetPropertyDoubleAsync("no-such-property").WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(MpvError.PropertyNotFound, ex.ErrorCode);
    }

    [Fact]
    public async Task ManualPump_InvalidNativeCommandFailsImmediatelyWithoutAReply()
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });

        Task result = client.CommandAsync("libmpvsharp-unknown-command");
        Assert.True(result.IsFaulted);
        MpvException error = await Assert.ThrowsAsync<MpvException>(() => result);
        Assert.Equal(MpvError.InvalidParameter, error.ErrorCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedSubmissionReturnsRegisteredTaskAndPreservesTheWinningFailure(bool disposeDuringSubmission)
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        var request = new PendingVoidMpvRequest();
        var submissionError = new InvalidOperationException("submission failed");

        Task result = client.SubmitAsyncRequest(request, _ =>
        {
            if (disposeDuringSubmission)
            {
                client.Dispose();
                return (int)MpvError.InvalidParameter;
            }

            throw submissionError;
        }, CancellationToken.None, abortable: false, "test");

        Assert.Same(request.Task, result);
        if (disposeDuringSubmission)
            await Assert.ThrowsAsync<ObjectDisposedException>(() => result);
        else
            Assert.Same(submissionError, await Assert.ThrowsAsync<InvalidOperationException>(() => result));
    }

    [Fact]
    public async Task CancellationDuringAcceptedSubmissionCompletesTheRegisteredTask()
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        using var source = new CancellationTokenSource();
        var request = new PendingVoidMpvRequest();

        Task result = client.SubmitAsyncRequest(request, _ =>
        {
            source.Cancel();
            return 0;
        }, source.Token, abortable: false, "test");

        client.Dispose();
        Assert.Same(request.Task, result);
        OperationCanceledException cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => result);
        Assert.Equal(source.Token, cancellation.CancellationToken);
    }

    [Fact]
    public async Task ManualPump_AsyncRequestsCancellationAndDisposeFailure_AreDeterministic()
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });

        // Pre-canceled token returns canceled immediately
        using (var preCanceled = new CancellationTokenSource())
        {
            preCanceled.Cancel();
            Task canceledTask = client.CommandAsync(["set", "volume", "10"], preCanceled.Token);
            Assert.True(canceledTask.IsCanceled);
        }

        // In-flight cancellation cancels immediately and late reply is safely ignored on DrainEvents
        using (var cts = new CancellationTokenSource())
        {
            Task<double> inflightGet = client.GetPropertyDoubleAsync("volume", cts.Token);
            Task inflightCmd = client.CommandAsync(["set", "volume", "33"], cts.Token);

            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inflightGet);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inflightCmd);

            // Drain late replies: must not throw or leak
            DrainUntil(() => client.DrainEvents() == 0, client);
        }

        // Normal async request completes when Manual pump drains
        Task setTask = client.SetPropertyAsync("volume", 77.0);
        DrainUntil(() => setTask.IsCompleted, client);
        await setTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(77.0, client.GetPropertyDouble("volume"), precision: 3);

        // Pending async request fails with ObjectDisposedException when Dispose() runs
        Task<double> pendingBeforeDispose = client.GetPropertyDoubleAsync("volume");
        client.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => pendingBeforeDispose.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void ObservationsDistinguishZeroFalseAndEmptyStringFromAnUnavailableValue()
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Manual });
        client.SetProperty("mute", false);
        client.SetProperty("sub-delay", 0.0);
        client.SetProperty("force-media-title", "");

        bool? muted = null;
        double? delay = null;
        string? title = null;
        using var muteSub = client.ObservePropertyBool("mute", change => muted = change.GetValueOrDefault(true));
        using var delaySub = client.ObservePropertyDouble("sub-delay", change => delay = change.GetValueOrDefault(-1));
        using var titleSub = client.ObservePropertyString("force-media-title", change => title = change.GetValueOrDefault("missing"));

        DrainUntil(() => muted.HasValue && delay.HasValue && title != null, client);
        Assert.False(muted);
        Assert.Equal(0, delay);
        Assert.Equal("", title);
    }

    [Fact]
    public async Task ObserveProperty_DeliversTypedChangesUnavailableStateAndUnobservesCleanly()
    {
        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient(options: new() { EventPumpMode = MpvEventPumpMode.Wakeup });

        var volumeUpdated = new TaskCompletionSource<MpvPropertyChange<double>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var unavailableObserved = new TaskCompletionSource<MpvPropertyChange<double>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var nodeObserved = new TaskCompletionSource<MpvPropertyChange<MpvNode>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var untypedObserved = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int volumeCallbacksAfterUnsubscribe = 0;

        IDisposable volSub = client.ObservePropertyDouble("volume", change =>
        {
            if (!change.TryGetValue(out double volume))
                return;
            if (Math.Abs(volume - 61.0) < 0.001)
                volumeUpdated.TrySetResult(change);
            else if (volumeUpdated.Task.IsCompleted && Math.Abs(volume - 91.0) < 0.001)
                Interlocked.Increment(ref volumeCallbacksAfterUnsubscribe);
        });

        using IDisposable timePosSub = client.ObservePropertyDouble("time-pos", change =>
        {
            if (!change.HasValue)
                unavailableObserved.TrySetResult(change);
        });

        MpvNode expectedNode = MpvNode.FromMap(new Dictionary<string, MpvNode> { ["a"] = 123L });
        using IDisposable nodeSub = client.ObservePropertyNode("user-data/obs-node", change =>
        {
            if (change.TryGetValue(out MpvNode? v) && expectedNode.Equals(v))
                nodeObserved.TrySetResult(change);
        });

        using IDisposable untypedSub = client.ObserveProperty("mute", name => untypedObserved.TrySetResult(name));

        await client.SetPropertyAsync("volume", 61.0).WaitAsync(TimeSpan.FromSeconds(5));
        await client.SetPropertyAsync("user-data/obs-node", expectedNode).WaitAsync(TimeSpan.FromSeconds(5));
        await client.SetPropertyAsync("mute", true).WaitAsync(TimeSpan.FromSeconds(5));

        MpvPropertyChange<double> volChange = await volumeUpdated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        MpvPropertyChange<double> timePosChange = await unavailableObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        MpvPropertyChange<MpvNode> nodeChange = await nodeObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        string untypedName = await untypedObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("volume", volChange.Name);
        Assert.True(volChange.TryGetValue(out double volume));
        Assert.Equal(61.0, volume, precision: 3);
        Assert.Equal("time-pos", timePosChange.Name);
        Assert.False(timePosChange.TryGetValue(out _));
        Assert.Equal(-1, timePosChange.GetValueOrDefault(-1));
        Assert.True(nodeChange.TryGetValue(out var node));
        Assert.Equal(expectedNode, node);
        Assert.Equal("mute", untypedName);

        // Unobserve and ensure subsequent change does not invoke callback
        volSub.Dispose();
        volSub.Dispose(); // idempotent

        await client.SetPropertyAsync("volume", 91.0).WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(50);
        Assert.Equal(0, Volatile.Read(ref volumeCallbacksAfterUnsubscribe));
    }

    [Fact]
    public async Task Events_DeliverClientMessageLogMessageShutdownRawEventAndIsolateExceptions()
    {
        var clientMessageTcs = new TaskCompletionSource<MpvClientMessageEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var logMessageTcs = new TaskCompletionSource<MpvLogMessageEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
        var shutdownTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rawShutdownTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unhandledTcs = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var rawEvents = new ConcurrentQueue<MpvEventId>();

        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient(options: new()
        {
            EventPumpMode = MpvEventPumpMode.DedicatedThread,
            DedicatedThreadName = "Test Mpv Pump",
        });
        client.LogMessage += (_, e) => logMessageTcs.TrySetResult(e);
        client.ClientMessage += (_, e) =>
        {
            if (e.Arguments.Count == 2 && e.Arguments[0] == "throw-me")
                throw new InvalidOperationException("user handler error");

            clientMessageTcs.TrySetResult(e);
        };
        client.UnhandledEventException += (_, e) => unhandledTcs.TrySetResult(e.Exception);
        client.EventReceived += (_, e) =>
        {
            rawEvents.Enqueue(e.EventId);
            if (e.EventId == MpvEventId.Shutdown)
                rawShutdownTcs.TrySetResult();
        };
        client.Shutdown += (_, _) => shutdownTcs.TrySetResult();
        client.RequestLogMessages(MpvLogLevel.Debug);

        // Trigger handler exception first, then valid client message to confirm pump keeps running
        await client.CommandAsync("script-message-to", client.ClientName, "throw-me", "1").WaitAsync(TimeSpan.FromSeconds(5));
        await client.CommandAsync("script-message-to", client.ClientName, "hello", "world").WaitAsync(TimeSpan.FromSeconds(5));

        Exception handlerEx = await unhandledTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsType<InvalidOperationException>(handlerEx);

        MpvClientMessageEventArgs msg = await clientMessageTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["hello", "world"], msg.Arguments);

        MpvLogMessageEventArgs log = await logMessageTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotEmpty(log.Text);

        // Trigger Shutdown via quit command
        await client.CommandAsync("quit").WaitAsync(TimeSpan.FromSeconds(5));
        await rawShutdownTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(shutdownTcs.Task.IsCompleted);

        Assert.Contains(MpvEventId.ClientMessage, rawEvents);
        Assert.Contains(MpvEventId.Shutdown, rawEvents);
    }

    [Fact]
    public void InitializationFailureDoesNotPublishAPlayerAndTheNextCreationSucceeds()
    {
        Assert.Throws<MpvException>(() => MpvPlayer.Create(configure => configure.SetOption("list-properties", "yes")));

        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient();
        Assert.True(client.TryGetPropertyDouble("volume", out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WakeupPump_DispatcherRejectOrThrow_FaultsPendingAndSubsequentAsyncRequests(bool throwOnPost)
    {
        var dispatcher = new QueuedTestDispatcher(throwOnPost);
        var unhandledReceived = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient(options: new()
        {
            EventPumpMode = MpvEventPumpMode.Wakeup,
            EventDispatcher = dispatcher,
        });
        client.UnhandledEventException += (_, e) => unhandledReceived.TrySetResult(e.Exception);

        Task<double> healthy = client.GetPropertyDoubleAsync("volume");
        await dispatcher.RunUntilAsync(healthy);
        Assert.True(await healthy >= 0);
        dispatcher.RejectFurtherPosts();
        Task<double> pending = client.GetPropertyDoubleAsync("volume");
        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Exception reported = await unhandledReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(reported, failed.InnerException);
        var later = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetPropertyDoubleAsync("volume").WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Same(reported, later.InnerException);
    }

    private static void DrainUntil(Func<bool> condition, MpvClient client)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            if (client.DrainEvents() == 0)
                Thread.Sleep(5);
        }
    }
}
