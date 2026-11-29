using LibMpv.Interop;

namespace LibMpvSharp;

internal sealed unsafe class DedicatedThreadMpvEventPump : IMpvEventPump
{
    private enum PumpState
    {
        Created = 0,
        Running = 1,
        Stopped = 2,
    }

    private readonly SafeMpvHandle _handle;
    private readonly IMpvRawEventSink _sink;
    private readonly string _threadName;
    private readonly Lock _lifecycleLock = new();

    private Thread? _workerThread;
    private int _state = (int)PumpState.Created;

    public DedicatedThreadMpvEventPump(
        SafeMpvHandle handle,
        IMpvRawEventSink sink,
        string? threadName = null)
    {
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(sink);
        if (threadName is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(threadName);

        _handle = handle;
        _sink = sink;
        _threadName = threadName ?? "LibMpvSharp Event Pump";
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (Interlocked.CompareExchange(ref _state, (int)PumpState.Running, (int)PumpState.Created) != (int)PumpState.Created)
                return;

            var thread = new Thread(RunEventLoop)
            {
                IsBackground = true,
                Name = _threadName,
            };

            try
            {
                thread.Start();
                _workerThread = thread;
            }
            catch
            {
                Interlocked.Exchange(ref _state, (int)PumpState.Stopped);
                throw;
            }
        }
    }

    public void Stop()
    {
        Thread? threadToJoin;

        lock (_lifecycleLock)
        {
            var previousState = (PumpState)Interlocked.Exchange(ref _state, (int)PumpState.Stopped);
            threadToJoin = _workerThread;

            if (previousState == PumpState.Running)
                WakeWorker();
        }

        if (threadToJoin is not null && threadToJoin != Thread.CurrentThread)
            threadToJoin.Join();
    }

    public void Dispose() => Stop();

    private void WakeWorker()
    {
        if (!_handle.TryAcquire(out var lease))
            return;

        using (lease)
            NativeMethods.mpv_wakeup(lease.Pointer);
    }

    private void RunEventLoop()
    {
        if (!_handle.TryAcquire(out var lease))
            return;

        using (lease)
        {
            while (IsRunning)
            {
                mpv_event* rawEvent = NativeMethods.mpv_wait_event(lease.Pointer, timeout: -1);
                if (!IsRunning)
                    return;

                if (rawEvent->event_id == mpv_event_id.MPV_EVENT_NONE)
                    continue;

                DispatchEvent(rawEvent);
            }
        }
    }

    private void DispatchEvent(mpv_event* rawEvent)
    {
        try
        {
            _sink.OnEvent(rawEvent);
        }
        catch (Exception ex)
        {
            try
            {
                _sink.OnUnhandledException(ex);
            }
            catch
            {
            }
        }
    }

    private bool IsRunning => Volatile.Read(ref _state) == (int)PumpState.Running;
}
