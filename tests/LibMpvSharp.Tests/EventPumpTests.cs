using System.Collections.Concurrent;
using LibMpv.Interop;

namespace LibMpvSharp.Tests;

public sealed class EventPumpTests
{
    [Fact]
    public void WakeupPump_YieldsToQueuedWorkAndDeliversTheEntireBurstInOrder()
    {
        var dispatcher = new SignalingDispatcher();
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventDispatcher = dispatcher });
        var received = new List<string>();
        client.ClientMessage += (_, message) => received.Add(message.Arguments[0]);

        string[] messages = Enumerable.Range(0, 256).Select(i => i.ToString()).ToArray();
        foreach (string message in messages)
            client.Command("script-message-to", client.ClientName, message);

        int countAtYield = -1;
        dispatcher.TryPost(() => countAtYield = received.Count);
        Assert.True(dispatcher.WaitAndRunOne(TimeSpan.FromSeconds(5)));
        Assert.True(dispatcher.WaitAndRunOne(TimeSpan.FromSeconds(5)));
        Assert.InRange(countAtYield, 1, messages.Length - 1);

        while (received.Count < messages.Length)
            Assert.True(dispatcher.WaitAndRunOne(TimeSpan.FromSeconds(5)));
        Assert.Equal(messages, received);
    }

    [Fact]
    public async Task WakeupPump_RejectingTheNextBatchFailsPendingRequests()
    {
        var dispatcher = new SignalingDispatcher();
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient(options: new() { EventDispatcher = dispatcher });
        for (int i = 0; i < 256; i++)
            client.Command("script-message-to", client.ClientName, "burst");

        Task<double> pending = client.GetPropertyDoubleAsync("volume");
        dispatcher.RejectPosts = true;
        Assert.True(dispatcher.WaitAndRunOne(TimeSpan.FromSeconds(5)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task WakeupPump_WithThreadPoolDispatcher_DeliversObservedPropertyAndAsyncReply()
    {
        using var handle = CreateInitializedHandle();
        var setReplyReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var updatedVolumeReceived = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);

        var sink = new CallbackSink(ev =>
        {
            if (ev.EventId == mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY && ev.ReplyUserData == 100)
                setReplyReceived.TrySetResult(ev.Error);

            if (ev.EventId == mpv_event_id.MPV_EVENT_PROPERTY_CHANGE &&
                ev.ReplyUserData == 1 &&
                ev.DoublePropertyValue is { } value &&
                Math.Abs(value - 42.0) < 0.001)
            {
                updatedVolumeReceived.TrySetResult(value);
            }
        });

        using var pump = new WakeupMpvEventPump(handle, ThreadPoolMpvEventDispatcher.Shared, sink);
        pump.Start();

        ObserveProperty(handle, replyUserData: 1, "volume\0"u8, mpv_format.MPV_FORMAT_DOUBLE);
        SetDoublePropertyAsync(handle, replyUserData: 100, "volume\0"u8, 42.0);

        int error = await setReplyReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        double volume = await updatedVolumeReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));

        pump.Stop();

        Assert.Equal(0, error);
        Assert.Equal(42.0, volume, precision: 3);
        Assert.Empty(sink.Exceptions);
    }

    [Fact]
    public void WakeupPump_WithQueuedDispatcher_AllowsSelfDisposeInsideCallback()
    {
        var handle = CreateInitializedHandle();
        var dispatcher = new SignalingDispatcher();
        WakeupMpvEventPump? pump = null;
        bool callbackExecuted = false;

        var sink = new CallbackSink(ev =>
        {
            if (ev.EventId == mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY && ev.ReplyUserData == 200)
            {
                callbackExecuted = true;
                pump!.Stop();
                handle.Dispose();
            }
        });

        pump = new WakeupMpvEventPump(handle, dispatcher, sink);
        pump.Start();

        SetDoublePropertyAsync(handle, replyUserData: 200, "volume\0"u8, 55.0);

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!callbackExecuted && DateTime.UtcNow < deadline)
            dispatcher.WaitAndRunOne(TimeSpan.FromMilliseconds(200));

        Assert.True(callbackExecuted);
        Assert.True(handle.IsClosed);
        Assert.Empty(sink.Exceptions);
    }

    [Fact]
    public async Task WakeupPump_IsolatesSinkExceptionsAndContinuesDraining()
    {
        using var handle = CreateInitializedHandle();
        var secondReplyReceived = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        var sink = new CallbackSink(ev =>
        {
            if (ev.EventId != mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY)
                return;

            if (ev.ReplyUserData == 1)
                throw new InvalidOperationException("simulated handler failure");

            if (ev.ReplyUserData == 2)
                secondReplyReceived.TrySetResult(ev.Error);
        });

        using var pump = new WakeupMpvEventPump(handle, ThreadPoolMpvEventDispatcher.Shared, sink);
        pump.Start();

        SetDoublePropertyAsync(handle, replyUserData: 1, "volume\0"u8, 30.0);
        SetDoublePropertyAsync(handle, replyUserData: 2, "volume\0"u8, 60.0);

        int secondError = await secondReplyReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        pump.Stop();

        Assert.Equal(0, secondError);
        Assert.Contains(sink.Exceptions, ex => ex is InvalidOperationException);
    }

    [Fact]
    public async Task DedicatedThreadPump_DeliversEventsAndAllowsSelfStopInsideCallback()
    {
        var handle = CreateInitializedHandle();
        var callbackDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DedicatedThreadMpvEventPump? pump = null;

        var sink = new CallbackSink(ev =>
        {
            if (ev.EventId == mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY && ev.ReplyUserData == 300)
            {
                pump!.Stop();
                handle.Dispose();
                callbackDone.TrySetResult();
            }
        });

        pump = new DedicatedThreadMpvEventPump(handle, sink);
        pump.Start();

        SetDoublePropertyAsync(handle, replyUserData: 300, "volume\0"u8, 77.0);

        await callbackDone.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(handle.IsClosed);
        Assert.Empty(sink.Exceptions);
    }

    [Fact]
    public void ManualPump_DrainsRealEventsAndRejectsReentrantDrain()
    {
        using var handle = CreateInitializedHandle();
        bool replyObserved = false;
        ManualMpvEventPump? pump = null;

        var sink = new CallbackSink(ev =>
        {
            if (ev.EventId == mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY && ev.ReplyUserData == 400)
            {
                replyObserved = true;
                pump!.Drain();
            }
        });

        pump = new ManualMpvEventPump(handle, sink);
        Assert.Throws<InvalidOperationException>(() => pump.Drain());

        pump.Start();
        SetDoublePropertyAsync(handle, replyUserData: 400, "volume\0"u8, 88.0);

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!replyObserved && DateTime.UtcNow < deadline)
        {
            pump.Drain(maxEvents: 16);
            if (!replyObserved)
                Thread.Sleep(10);
        }

        Assert.True(replyObserved);
        Assert.Contains(sink.Exceptions, ex => ex is InvalidOperationException);
    }

    [Fact]
    public async Task WakeupPump_DispatcherThrowsOnTryPost_ReportsExceptionOffWakeupThreadAndAllowsStop()
    {
        using var handle = CreateInitializedHandle();
        var exceptionReported = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        WakeupMpvEventPump? pump = null;

        var sink = new CallbackSink(
            _ => { },
            ex =>
            {
                pump!.Stop();
                exceptionReported.TrySetResult(ex);
            });

        pump = new WakeupMpvEventPump(handle, new ThrowingDispatcher(), sink);
        pump.Start();

        Exception reported = await exceptionReported.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsType<InvalidOperationException>(reported);
    }

    [Fact]
    public async Task DedicatedThreadPump_ConcurrentStopCalls_WaitForWorkerExit()
    {
        using var handle = CreateInitializedHandle();
        var callbackEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var allowCallbackExit = new ManualResetEventSlim(false);
        int callbackFinished = 0;

        var sink = new CallbackSink(ev =>
        {
            if (ev.EventId == mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY && ev.ReplyUserData == 500)
            {
                callbackEntered.TrySetResult();
                allowCallbackExit.Wait(TimeSpan.FromSeconds(5));
                Volatile.Write(ref callbackFinished, 1);
            }
        });

        using var pump = new DedicatedThreadMpvEventPump(handle, sink);
        pump.Start();

        SetDoublePropertyAsync(handle, replyUserData: 500, "volume\0"u8, 66.0);
        await callbackEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var stop1 = Task.Run(() => pump.Stop());
        var stop2 = Task.Run(() => pump.Stop());

        await Task.Delay(50);
        Assert.False(stop1.IsCompleted);
        Assert.False(stop2.IsCompleted);

        allowCallbackExit.Set();
        await Task.WhenAll(stop1, stop2).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, Volatile.Read(ref callbackFinished));
        Assert.Empty(sink.Exceptions);
    }

    private static unsafe SafeMpvHandle CreateInitializedHandle()
    {
        mpv_handle* raw = NativeMethods.mpv_create();
        Assert.True(raw is not null, "mpv_create returned null.");

        var handle = new SafeMpvHandle(raw, terminateOnDestroy: true);
        using var lease = handle.Acquire();

        SetOption(lease.Pointer, "vo\0"u8, "null\0"u8);
        SetOption(lease.Pointer, "ao\0"u8, "null\0"u8);

        int initResult = NativeMethods.mpv_initialize(lease.Pointer);
        Assert.Equal(0, initResult);
        return handle;
    }

    private static unsafe void SetOption(mpv_handle* handle, ReadOnlySpan<byte> nameUtf8, ReadOnlySpan<byte> valueUtf8)
    {
        fixed (byte* namePtr = nameUtf8)
        fixed (byte* valuePtr = valueUtf8)
        {
            int result = NativeMethods.mpv_set_option_string(handle, (sbyte*)namePtr, (sbyte*)valuePtr);
            Assert.Equal(0, result);
        }
    }

    private static unsafe void ObserveProperty(SafeMpvHandle handle, ulong replyUserData, ReadOnlySpan<byte> nameUtf8, mpv_format format)
    {
        using var lease = handle.Acquire();
        fixed (byte* namePtr = nameUtf8)
        {
            int result = NativeMethods.mpv_observe_property(lease.Pointer, replyUserData, (sbyte*)namePtr, format);
            Assert.Equal(0, result);
        }
    }

    private static unsafe void SetDoublePropertyAsync(SafeMpvHandle handle, ulong replyUserData, ReadOnlySpan<byte> nameUtf8, double value)
    {
        using var lease = handle.Acquire();
        fixed (byte* namePtr = nameUtf8)
        {
            int result = NativeMethods.mpv_set_property_async(
                lease.Pointer,
                replyUserData,
                (sbyte*)namePtr,
                mpv_format.MPV_FORMAT_DOUBLE,
                &value);
            Assert.Equal(0, result);
        }
    }

    private readonly record struct EventSnapshot(
        mpv_event_id EventId,
        int Error,
        ulong ReplyUserData,
        double? DoublePropertyValue);

    private sealed class CallbackSink(
        Action<EventSnapshot> onEvent,
        Action<Exception>? onUnhandledException = null,
        Action<Exception>? onPumpFaulted = null) : IMpvRawEventSink
    {
        public ConcurrentQueue<Exception> Exceptions { get; } = new();
        public ConcurrentQueue<Exception> Faults { get; } = new();

        public unsafe void OnEvent(mpv_event* rawEvent)
        {
            double? doubleValue = null;
            if (rawEvent->event_id == mpv_event_id.MPV_EVENT_PROPERTY_CHANGE && rawEvent->data is not null)
            {
                var prop = (mpv_event_property*)rawEvent->data;
                if (prop->format == mpv_format.MPV_FORMAT_DOUBLE && prop->data is not null)
                    doubleValue = *(double*)prop->data;
            }

            onEvent(new EventSnapshot(rawEvent->event_id, rawEvent->error, rawEvent->reply_userdata, doubleValue));
        }

        public void OnUnhandledException(Exception exception)
        {
            Exceptions.Enqueue(exception);
            onUnhandledException?.Invoke(exception);
        }

        public void OnPumpFaulted(Exception exception)
        {
            Faults.Enqueue(exception);
            onPumpFaulted?.Invoke(exception);
        }
    }

    private sealed class ThrowingDispatcher : IMpvEventDispatcher
    {
        public bool TryPost(Action callback) =>
            throw new InvalidOperationException("simulated dispatcher failure");
    }

    private sealed class SignalingDispatcher : IMpvEventDispatcher
    {
        private readonly ConcurrentQueue<Action> _queue = new();
        private readonly SemaphoreSlim _signal = new(0);
        public bool RejectPosts { get; set; }

        public bool TryPost(Action callback)
        {
            if (RejectPosts)
                return false;

            _queue.Enqueue(callback);
            _signal.Release();
            return true;
        }

        public bool WaitAndRunOne(TimeSpan timeout)
        {
            if (!_signal.Wait(timeout))
                return false;

            if (_queue.TryDequeue(out var callback))
            {
                callback();
                return true;
            }

            return false;
        }
    }
}
