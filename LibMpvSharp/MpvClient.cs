using System.Collections.Concurrent;
using LibMpv.Interop;

namespace LibMpvSharp;

/// <summary>An independently disposable command and event connection to a player.</summary>
public sealed unsafe partial class MpvClient : IDisposable, IAsyncDisposable
{
    private readonly SafeMpvHandle _handle;
    private readonly IMpvEventPump _pump;
    private readonly Lock _requestLock = new();
    private readonly ConcurrentDictionary<ulong, IPendingMpvRequest> _pendingRequests = new();
    private readonly ConcurrentDictionary<ulong, IMpvPropertyObserver> _propertyObservers = new();
    private readonly ConcurrentDictionary<ulong, IMpvHookHandler> _hookHandlers = new();

    private Task? _closeTask;
    private bool _requestsClosed;
    private Exception? _pumpFault;
    private long _nextUserData;

    public static Version BindingApiVersion { get; } = new(
        (int)(NativeMethods.MPV_CLIENT_API_VERSION >> 16),
        (int)(NativeMethods.MPV_CLIENT_API_VERSION & 0xFFFF));

    public static Version GetClientApiVersion()
    {
        ulong raw = NativeMethods.mpv_client_api_version().Value;
        return new Version((int)(raw >> 16), (int)(raw & 0xFFFF));
    }

    internal MpvClient(MpvPlayer owner, SafeMpvHandle handle, MpvClientOptions options)
    {
        Player = owner;
        _handle = handle;
        EventPumpMode = options.EventPumpMode;
        _pump = CreateEventPump(options);
    }

    internal void Start() => _pump.Start();

    private IMpvEventPump CreateEventPump(MpvClientOptions options)
    {
        var router = new MpvEventRouter(this);
        return options.EventPumpMode switch
        {
            MpvEventPumpMode.Wakeup => new WakeupMpvEventPump(_handle, options.EventDispatcher ?? ThreadPoolMpvEventDispatcher.Shared, router),
            MpvEventPumpMode.DedicatedThread => new DedicatedThreadMpvEventPump(_handle, router, options.DedicatedThreadName),
            MpvEventPumpMode.Manual => new ManualMpvEventPump(_handle, router),
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.EventPumpMode, "Unsupported event pump mode.")
        };
    }

    public bool IsDisposed => Volatile.Read(ref _closeTask) is not null || Player.IsDisposed;

    public MpvPlayer Player { get; }

    public MpvEventPumpMode EventPumpMode { get; }

    public string ClientName
    {
        get
        {
            using SafeMpvHandle.Lease lease = AcquireActiveHandle();
            return MpvMarshaling.DecodeUtf8(NativeMethods.mpv_client_name(lease.Pointer));
        }
    }

    public long ClientId
    {
        get
        {
            using SafeMpvHandle.Lease lease = AcquireActiveHandle();
            return NativeMethods.mpv_client_id(lease.Pointer);
        }
    }

    public event EventHandler? FileLoaded;
    public event EventHandler? Seek;
    public event EventHandler? PlaybackRestart;
    public event EventHandler? VideoReconfig;
    public event EventHandler? AudioReconfig;
    public event EventHandler? QueueOverflow;
    public event EventHandler? Shutdown;

    public event EventHandler<MpvStartFileEventArgs>? StartFile;
    public event EventHandler<MpvEndFileEventArgs>? EndFile;
    public event EventHandler<MpvLogMessageEventArgs>? LogMessage;
    public event EventHandler<MpvClientMessageEventArgs>? ClientMessage;
    public event EventHandler<MpvRawEventArgs>? EventReceived;
    public event EventHandler<MpvUnhandledExceptionEventArgs>? UnhandledEventException;

    public int DrainEvents(int maxEvents = int.MaxValue)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        if (_pump is not ManualMpvEventPump manual)
            throw new InvalidOperationException("DrainEvents can only be called when EventPumpMode is Manual.");
        return manual.Drain(maxEvents);
    }

    public long GetTimeMicroseconds()
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        return NativeMethods.mpv_get_time_us(lease.Pointer);
    }

    public long GetTimeNanoseconds()
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        return NativeMethods.mpv_get_time_ns(lease.Pointer);
    }

    public void SetOption(string name, string value)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        new MpvPlayerConfiguration(lease.Pointer).SetOption(name, value);
    }

    public void SetOption(string name, bool value)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        new MpvPlayerConfiguration(lease.Pointer).SetOption(name, value);
    }

    public void SetOption(string name, long value)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        new MpvPlayerConfiguration(lease.Pointer).SetOption(name, value);
    }

    public void SetOption(string name, double value)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        new MpvPlayerConfiguration(lease.Pointer).SetOption(name, value);
    }

    public void SetOption(string name, MpvNode value)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        new MpvPlayerConfiguration(lease.Pointer).SetOption(name, value);
    }

    public void LoadConfigFile(string filePath)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        new MpvPlayerConfiguration(lease.Pointer).LoadConfigFile(filePath);
    }

    public void RequestLogMessages(MpvLogLevel minLevel) =>
        RequestLogMessages(minLevel.ToNativeLevelString());

    public void RequestLogMessages(string minLevel)
    {
        ArgumentException.ThrowIfNullOrEmpty(minLevel);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var levelBuf = new MpvMarshaling.Utf8CString(minLevel, stackalloc byte[64]);

        fixed (byte* levelPtr = levelBuf.Span)
        {
            int rc = NativeMethods.mpv_request_log_messages(lease.Pointer, (sbyte*)levelPtr);
            MpvException.ThrowIfFailed(rc, nameof(RequestLogMessages));
        }
    }

    public void RequestEvent(MpvEventId eventId, bool enabled)
    {
        if (eventId == MpvEventId.None || !Enum.IsDefined(eventId))
            throw new ArgumentOutOfRangeException(nameof(eventId), eventId, "Unsupported event ID.");

        if (!enabled && IsReservedEvent(eventId))
            throw new ArgumentException($"Event '{eventId}' is required by LibMpvSharp internal dispatch and cannot be disabled.", nameof(eventId));

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        int rc = NativeMethods.mpv_request_event(lease.Pointer, (mpv_event_id)eventId, enabled ? 1 : 0);
        MpvException.ThrowIfFailed(rc, nameof(RequestEvent));
    }

    private static bool IsReservedEvent(MpvEventId eventId) =>
        eventId is
            MpvEventId.Shutdown or
            MpvEventId.GetPropertyReply or
            MpvEventId.SetPropertyReply or
            MpvEventId.CommandReply or
            MpvEventId.PropertyChange or
            MpvEventId.Hook;

    private SafeMpvHandle.Lease AcquireActiveHandle()
    {
        lock (_requestLock)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return _handle.Acquire();
        }
    }

    private void ThrowIfCannotStartAsyncRequest()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        Exception? pumpFault = Volatile.Read(ref _pumpFault);
        if (pumpFault is not null)
            throw new InvalidOperationException("The event pump has faulted and cannot complete asynchronous requests.", pumpFault);
    }

    private ulong NextUserData() => unchecked((ulong)Interlocked.Increment(ref _nextUserData));

    private void RegisterPendingRequestOrThrow(ulong id, IPendingMpvRequest request)
    {
        lock (_requestLock)
        {
            if (_requestsClosed)
            {
                Exception? pumpFault = Volatile.Read(ref _pumpFault);
                if (pumpFault is not null)
                    throw new InvalidOperationException("The event pump has faulted and cannot complete asynchronous requests.", pumpFault);

                throw new ObjectDisposedException(nameof(MpvClient));
            }

            if (!_pendingRequests.TryAdd(id, request))
                throw new InvalidOperationException("Failed to register pending asynchronous request.");
        }
    }

    // submit runs synchronously while its caller owns the native argument buffers.
    internal Task<TResult> SubmitAsyncRequest<TResult>(
        PendingMpvRequestBase<TResult> request,
        Func<ulong, int> submit,
        CancellationToken cancellationToken,
        bool abortable,
        string operation,
        string? propertyName = null)
    {
        ulong id = NextUserData();
        RegisterPendingRequestOrThrow(id, request);
        try
        {
            int rc = submit(id);
            if (rc < 0)
            {
                string context = propertyName is null ? operation : $"{operation}('{propertyName}')";
                throw MpvException.FromErrorCode(rc, context);
            }

            request.AttachCancellation(this, id, cancellationToken, abortable);
        }
        catch (Exception ex)
        {
            if (_pendingRequests.TryRemove(id, out IPendingMpvRequest? pending))
                pending.Fail(ex);
        }

        return request.Task;
    }

    private void OnEventPumpFaulted(Exception fault)
    {
        Interlocked.CompareExchange(ref _pumpFault, fault, null);
        FailAllPendingRequests(new InvalidOperationException("The event pump has faulted and cannot complete asynchronous requests.", fault));
    }

    private bool TryRegisterPropertyObserver(ulong id, IMpvPropertyObserver observer)
    {
        lock (_requestLock)
        {
            if (_requestsClosed)
                return false;

            return _propertyObservers.TryAdd(id, observer);
        }
    }

    internal void CancelPendingRequest(ulong id, CancellationToken cancellationToken, bool abortable)
    {
        if (!_pendingRequests.TryRemove(id, out IPendingMpvRequest? request))
            return;

        try
        {
            if (abortable && _handle.TryAcquire(out SafeMpvHandle.Lease lease))
            {
                using (lease)
                    NativeMethods.mpv_abort_async_command(lease.Pointer, id);
            }
        }
        finally
        {
            request.Cancel(cancellationToken);
        }
    }

    private void FailAllPendingRequests(Exception reason)
    {
        lock (_requestLock)
            _requestsClosed = true;

        foreach (ulong id in _pendingRequests.Keys)
        {
            if (_pendingRequests.TryRemove(id, out IPendingMpvRequest? request))
                request.Fail(reason);
        }
    }

    private void DispatchEvent(mpv_event* rawEvent)
    {
        if (IsDisposed)
            return;
        switch (rawEvent->event_id)
        {
            case mpv_event_id.MPV_EVENT_GET_PROPERTY_REPLY:
            case mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY:
            case mpv_event_id.MPV_EVENT_COMMAND_REPLY:
                if (_pendingRequests.TryRemove(rawEvent->reply_userdata, out IPendingMpvRequest? request))
                    request.CompleteFromNativeEvent(rawEvent);
                break;

            case mpv_event_id.MPV_EVENT_PROPERTY_CHANGE:
                if (rawEvent->data is not null &&
                    _propertyObservers.TryGetValue(rawEvent->reply_userdata, out IMpvPropertyObserver? observer))
                {
                    InvokeSafely(() => observer.OnPropertyChange((mpv_event_property*)rawEvent->data));
                }
                break;

            case mpv_event_id.MPV_EVENT_SHUTDOWN:
                FailAllPendingRequests(new InvalidOperationException("The mpv instance has shut down."));
                RaiseEvent(Shutdown);
                break;

            case mpv_event_id.MPV_EVENT_START_FILE:
                RaiseStartFile(rawEvent);
                break;

            case mpv_event_id.MPV_EVENT_END_FILE:
                RaiseEndFile(rawEvent);
                break;

            case mpv_event_id.MPV_EVENT_FILE_LOADED:
                RaiseEvent(FileLoaded);
                break;

            case mpv_event_id.MPV_EVENT_SEEK:
                RaiseEvent(Seek);
                break;

            case mpv_event_id.MPV_EVENT_PLAYBACK_RESTART:
                RaiseEvent(PlaybackRestart);
                break;

            case mpv_event_id.MPV_EVENT_VIDEO_RECONFIG:
                RaiseEvent(VideoReconfig);
                break;

            case mpv_event_id.MPV_EVENT_AUDIO_RECONFIG:
                RaiseEvent(AudioReconfig);
                break;

            case mpv_event_id.MPV_EVENT_QUEUE_OVERFLOW:
                RaiseEvent(QueueOverflow);
                break;

            case mpv_event_id.MPV_EVENT_LOG_MESSAGE:
                RaiseLogMessage(rawEvent);
                break;

            case mpv_event_id.MPV_EVENT_CLIENT_MESSAGE:
                RaiseClientMessage(rawEvent);
                break;

            case mpv_event_id.MPV_EVENT_HOOK:
                DispatchHook(rawEvent);
                break;
        }

        EventHandler<MpvRawEventArgs>? rawHandler = EventReceived;
        if (!IsDisposed && rawHandler is not null)
        {
            var args = new MpvRawEventArgs(
                (MpvEventId)rawEvent->event_id,
                (MpvError)rawEvent->error,
                rawEvent->reply_userdata);
            InvokeSafely(() => rawHandler(this, args));
        }
    }

    private void RaiseStartFile(mpv_event* rawEvent)
    {
        EventHandler<MpvStartFileEventArgs>? handler = StartFile;
        if (handler is null)
            return;

        long playlistEntryId = rawEvent->data is not null
            ? ((mpv_event_start_file*)rawEvent->data)->playlist_entry_id
            : 0;

        var args = new MpvStartFileEventArgs(playlistEntryId);
        InvokeSafely(() => handler(this, args));
    }

    private void RaiseEndFile(mpv_event* rawEvent)
    {
        EventHandler<MpvEndFileEventArgs>? handler = EndFile;
        if (handler is null || rawEvent->data is null)
            return;

        var endFile = (mpv_event_end_file*)rawEvent->data;
        var args = new MpvEndFileEventArgs(
            (MpvEndFileReason)endFile->reason,
            (MpvError)endFile->error,
            endFile->playlist_entry_id,
            endFile->playlist_insert_id,
            endFile->playlist_insert_num_entries);
        InvokeSafely(() => handler(this, args));
    }

    private void RaiseLogMessage(mpv_event* rawEvent)
    {
        EventHandler<MpvLogMessageEventArgs>? handler = LogMessage;
        if (handler is null || rawEvent->data is null)
            return;

        var msg = (mpv_event_log_message*)rawEvent->data;
        var args = new MpvLogMessageEventArgs(
            MpvMarshaling.DecodeUtf8(msg->prefix),
            MpvMarshaling.DecodeUtf8(msg->level),
            MpvMarshaling.DecodeUtf8(msg->text),
            (MpvLogLevel)msg->log_level);
        InvokeSafely(() => handler(this, args));
    }

    private void RaiseClientMessage(mpv_event* rawEvent)
    {
        EventHandler<MpvClientMessageEventArgs>? handler = ClientMessage;
        if (handler is null || rawEvent->data is null)
            return;

        var msg = (mpv_event_client_message*)rawEvent->data;
        string[] arguments;
        if (msg->num_args > 0 && msg->args is not null)
        {
            arguments = new string[msg->num_args];
            for (int i = 0; i < msg->num_args; i++)
                arguments[i] = MpvMarshaling.DecodeUtf8(msg->args[i]);
        }
        else
        {
            arguments = [];
        }

        var args = new MpvClientMessageEventArgs(Array.AsReadOnly(arguments));
        InvokeSafely(() => handler(this, args));
    }

    private void RaiseEvent(EventHandler? handler)
    {
        if (handler is null)
            return;

        InvokeSafely(() => handler(this, EventArgs.Empty));
    }

    private void InvokeSafely(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ReportUnhandledException(ex);
        }
    }

    private void ReportUnhandledException(Exception exception)
    {
        EventHandler<MpvUnhandledExceptionEventArgs>? handler = UnhandledEventException;
        if (handler is null)
            return;

        try
        {
            using var scope = new CallbackScope(this);
            handler(this, new MpvUnhandledExceptionEventArgs(exception));
        }
        catch
        {
        }
    }

    private sealed class MpvEventRouter(MpvClient owner) : IMpvRawEventSink
    {
        // A running native callback or worker must not keep an abandoned player graph alive.
        private readonly WeakReference<MpvClient> _owner = new(owner);

        public void OnEvent(mpv_event* rawEvent)
        {
            if (_owner.TryGetTarget(out MpvClient? client))
            {
                using var scope = new CallbackScope(client);
                client.DispatchEvent(rawEvent);
            }
        }

        public void OnUnhandledException(Exception exception)
        {
            if (_owner.TryGetTarget(out MpvClient? client))
                client.ReportUnhandledException(exception);
        }

        public void OnPumpFaulted(Exception exception)
        {
            if (_owner.TryGetTarget(out MpvClient? client))
                client.OnEventPumpFaulted(exception);
        }
    }
}
