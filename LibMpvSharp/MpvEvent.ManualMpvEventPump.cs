using LibMpv.Interop;

namespace LibMpvSharp;

internal sealed unsafe class ManualMpvEventPump : IMpvEventPump
{
    private enum PumpState
    {
        Created = 0,
        Running = 1,
        Stopped = 2,
    }

    private readonly SafeMpvHandle _handle;
    private readonly IMpvRawEventSink _sink;

    private int _isDraining;
    private int _state = (int)PumpState.Created;

    public ManualMpvEventPump(SafeMpvHandle handle, IMpvRawEventSink sink)
    {
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(sink);

        _handle = handle;
        _sink = sink;
    }

    public void Start() =>
        Interlocked.CompareExchange(ref _state, (int)PumpState.Running, (int)PumpState.Created);

    public void Stop() =>
        Interlocked.Exchange(ref _state, (int)PumpState.Stopped);

    public void Dispose() => Stop();

    public int Drain(int maxEvents = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxEvents, 0);

        PumpState state = CurrentState;
        if (state == PumpState.Created)
            throw new InvalidOperationException("The manual event pump must be started before draining events.");

        if (state == PumpState.Stopped)
            return 0;

        if (Interlocked.CompareExchange(ref _isDraining, 1, 0) != 0)
            throw new InvalidOperationException("Concurrent or reentrant Drain is not allowed.");

        try
        {
            if (CurrentState != PumpState.Running)
                return 0;

            if (!_handle.TryAcquire(out var lease))
                return 0;

            using (lease)
                return DrainAvailableEvents(lease.Pointer, maxEvents);
        }
        finally
        {
            Volatile.Write(ref _isDraining, 0);
        }
    }

    private int DrainAvailableEvents(mpv_handle* handle, int maxEvents)
    {
        int processedCount = 0;

        while (processedCount < maxEvents && CurrentState == PumpState.Running)
        {
            mpv_event* rawEvent = NativeMethods.mpv_wait_event(handle, timeout: 0);
            if (rawEvent->event_id == mpv_event_id.MPV_EVENT_NONE)
                break;

            processedCount++;
            DispatchEvent(rawEvent);
        }

        return processedCount;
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

    private PumpState CurrentState => (PumpState)Volatile.Read(ref _state);
}
