using System.Collections.Concurrent;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvClient : IDisposable, IAsyncDisposable
{
    private const int StateCreated = 0;
    private const int StateInitialized = 1;
    private const int StateDisposed = 2;

    private readonly SafeMpvHandle _handle;
    private readonly IMpvEventPump _pump;
    private readonly ManualMpvEventPump? _manualPump;
    private readonly Lock _lifecycleLock = new();
    private readonly Lock _requestLock = new();
    private readonly ConcurrentDictionary<ulong, IPendingMpvRequest> _pendingRequests = new();
    private readonly ConcurrentDictionary<ulong, IMpvPropertyObserver> _propertyObservers = new();

    private int _lifecycleState = StateCreated;
    private int _hasActiveRenderContext;
    private bool _requestsClosed;
    private long _nextUserData;

    public MpvClient(MpvClientOptions? options = null)
    {
        options ??= new MpvClientOptions();
        options.Validate();

        mpv_handle* raw = NativeMethods.mpv_create();
        if (raw is null)
            throw new InvalidOperationException("mpv_create returned null. Verify native libmpv initialization and LC_NUMERIC.");

        _handle = new SafeMpvHandle(raw, terminateOnDestroy: true);
        EventPumpMode = options.EventPumpMode;

        try
        {
            var router = new MpvEventRouter(this);
            switch (options.EventPumpMode)
            {
                case MpvEventPumpMode.Wakeup:
                    _pump = new WakeupMpvEventPump(
                        _handle,
                        options.EventDispatcher ?? ThreadPoolMpvEventDispatcher.Shared,
                        router);
                    break;

                case MpvEventPumpMode.DedicatedThread:
                    _pump = options.DedicatedThreadName is null
                        ? new DedicatedThreadMpvEventPump(_handle, router)
                        : new DedicatedThreadMpvEventPump(_handle, router, options.DedicatedThreadName);
                    break;

                case MpvEventPumpMode.Manual:
                    _manualPump = new ManualMpvEventPump(_handle, router);
                    _pump = _manualPump;
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(options), options.EventPumpMode, "Unsupported event pump mode.");
            }
        }
        catch
        {
            _handle.Dispose();
            throw;
        }
    }

    public static MpvClient CreateAndInitialize(
        MpvClientOptions? options = null,
        Action<MpvClient>? configure = null)
    {
        var client = new MpvClient(options);
        try
        {
            configure?.Invoke(client);
            client.Initialize();
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public bool IsInitialized => Volatile.Read(ref _lifecycleState) == StateInitialized;

    public bool IsDisposed => Volatile.Read(ref _lifecycleState) == StateDisposed;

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

    public void Initialize()
    {
        lock (_lifecycleLock)
        {
            int state = Volatile.Read(ref _lifecycleState);
            ObjectDisposedException.ThrowIf(state == StateDisposed, this);

            if (state == StateInitialized)
                throw new InvalidOperationException("MpvClient has already been initialized.");

            using SafeMpvHandle.Lease lease = _handle.Acquire();
            int rc = NativeMethods.mpv_initialize(lease.Pointer);
            MpvException.ThrowIfFailed(rc, nameof(NativeMethods.mpv_initialize));

            Volatile.Write(ref _lifecycleState, StateInitialized);
            _pump.Start();
        }
    }

    public int DrainEvents(int maxEvents = int.MaxValue)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);

        if (_manualPump is null)
            throw new InvalidOperationException("DrainEvents can only be called when EventPumpMode is Manual.");

        if (!IsInitialized)
            throw new InvalidOperationException("MpvClient must be initialized before draining events.");

        return _manualPump.Drain(maxEvents);
    }

    public void SetOption(string name, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        using var valueBuf = new MpvMarshaling.Utf8CString(value, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        fixed (byte* valuePtr = valueBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option_string(lease.Pointer, (sbyte*)namePtr, (sbyte*)valuePtr);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, bool value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        int flag = value ? 1 : 0;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_FLAG, &flag);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, long value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_INT64, &value);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, double value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_DOUBLE, &value);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, MpvNode value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        using var nodeScope = MpvMarshaling.NativeMpvNodeScope.Create(value);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_NODE, &nodeScope.RootNode);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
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
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        int rc = NativeMethods.mpv_request_event(lease.Pointer, (mpv_event_id)eventId, enabled ? 1 : 0);
        MpvException.ThrowIfFailed(rc, nameof(RequestEvent));
    }

    public void Dispose()
    {
        if (!BeginDispose())
            return;

        _pump.Dispose();
        FailAllPendingRequests(new ObjectDisposedException(nameof(MpvClient)));
        _propertyObservers.Clear();
        _handle.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        if (!BeginDispose())
            return ValueTask.CompletedTask;

        if (EventPumpMode == MpvEventPumpMode.DedicatedThread)
        {
            FailAllPendingRequests(new ObjectDisposedException(nameof(MpvClient)));
            _propertyObservers.Clear();

            return new ValueTask(Task.Run(() =>
            {
                _pump.Dispose();
                _handle.Dispose();
            }));
        }

        _pump.Dispose();
        FailAllPendingRequests(new ObjectDisposedException(nameof(MpvClient)));
        _propertyObservers.Clear();

        return new ValueTask(Task.Run(_handle.Dispose));
    }

    private bool BeginDispose()
    {
        lock (_lifecycleLock)
        {
            if (Volatile.Read(ref _lifecycleState) == StateDisposed)
                return false;

            Volatile.Write(ref _lifecycleState, StateDisposed);
        }

        lock (_requestLock)
            _requestsClosed = true;

        return true;
    }

    private SafeMpvHandle.Lease AcquireActiveHandle()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        return _handle.Acquire();
    }

    private void ThrowIfCannotStartAsyncRequest()
    {
        int state = Volatile.Read(ref _lifecycleState);
        ObjectDisposedException.ThrowIf(state == StateDisposed, this);

        if (state != StateInitialized)
            throw new InvalidOperationException("MpvClient must be initialized before starting asynchronous operations.");
    }

    private ulong NextUserData() => unchecked((ulong)Interlocked.Increment(ref _nextUserData));

    private bool TryRegisterPendingRequest(ulong id, IPendingMpvRequest request)
    {
        lock (_requestLock)
        {
            if (_requestsClosed)
                return false;

            return _pendingRequests.TryAdd(id, request);
        }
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

    internal void CancelPendingRequest(ulong id, IPendingMpvRequest request, CancellationToken cancellationToken, bool abortable)
    {
        if (!_pendingRequests.TryRemove(id, out _))
            return;

        if (abortable && _handle.TryAcquire(out SafeMpvHandle.Lease lease))
        {
            using (lease)
                NativeMethods.mpv_abort_async_command(lease.Pointer, id);
        }

        request.Cancel(cancellationToken);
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
        }

        EventHandler<MpvRawEventArgs>? rawHandler = EventReceived;
        if (rawHandler is not null)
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
            handler(this, new MpvUnhandledExceptionEventArgs(exception));
        }
        catch
        {
        }
    }

    private sealed class MpvEventRouter(MpvClient owner) : IMpvRawEventSink
    {
        public void OnEvent(mpv_event* rawEvent) => owner.DispatchEvent(rawEvent);

        public void OnUnhandledException(Exception exception) => owner.ReportUnhandledException(exception);
    }
}
