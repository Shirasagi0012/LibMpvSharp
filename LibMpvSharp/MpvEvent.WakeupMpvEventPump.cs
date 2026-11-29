using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

internal sealed unsafe class WakeupMpvEventPump : IMpvEventPump
{
    private enum PumpState
    {
        Created = 0,
        Idle = 1,
        Scheduled = 2,
        Draining = 3,
        DrainingWithPendingWakeup = 4,
        Stopped = 5,
    }

    private readonly SafeMpvHandle _handle;
    private readonly IMpvEventDispatcher _dispatcher;
    private readonly IMpvRawEventSink _sink;
    private readonly Action _drainAction;
    private readonly Lock _lifecycleLock = new();

    private GCHandle _selfHandle;
    private int _state = (int)PumpState.Created;

    public WakeupMpvEventPump(
        SafeMpvHandle handle,
        IMpvEventDispatcher dispatcher,
        IMpvRawEventSink sink)
    {
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(sink);

        _handle = handle;
        _dispatcher = dispatcher;
        _sink = sink;
        _drainAction = Drain;
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (!TryTransition(from: PumpState.Created, to: PumpState.Idle))
                return;

            if (!TryRegisterWakeupCallback())
                ExchangeState(PumpState.Stopped);
        }
    }

    public void Stop()
    {
        lock (_lifecycleLock)
        {
            ExchangeState(PumpState.Stopped);
            UnregisterWakeupCallback();
        }
    }

    public void Dispose() => Stop();

    private bool TryRegisterWakeupCallback()
    {
        if (!_handle.TryAcquire(out var lease))
            return false;

        using (lease)
        {
            // The player owns the pump and unregisters this slot during teardown. A native
            // wakeup must not root the user dispatcher and its entire player graph.
            _selfHandle = GCHandle.Alloc(this, GCHandleType.Weak);
            try
            {
                NativeMethods.mpv_set_wakeup_callback(lease.Pointer, &OnNativeWakeup, (void*)GCHandle.ToIntPtr(_selfHandle));
                return true;
            }
            catch
            {
                _selfHandle.Free();
                ExchangeState(PumpState.Stopped);
                throw;
            }
        }
    }

    private void UnregisterWakeupCallback()
    {
        if (!_selfHandle.IsAllocated)
            return;

        if (_handle.TryAcquire(out var lease))
        {
            using (lease)
                NativeMethods.mpv_set_wakeup_callback(lease.Pointer, null, null);
        }

        _selfHandle.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeWakeup(void* userdata)
    {
        try
        {
            if (userdata is null)
                return;

            var handle = GCHandle.FromIntPtr((nint)userdata);
            if (handle.Target is WakeupMpvEventPump pump)
                pump.OnWakeup();
        }
        catch
        {
        }
    }

    private void OnWakeup()
    {
        while (true)
        {
            switch (CurrentState)
            {
                case PumpState.Idle:
                    if (TryTransition(from: PumpState.Idle, to: PumpState.Scheduled))
                    {
                        PostDrain();
                        return;
                    }
                    break;

                case PumpState.Draining:
                    if (TryTransition(from: PumpState.Draining, to: PumpState.DrainingWithPendingWakeup))
                        return;
                    break;

                case PumpState.Created:
                case PumpState.Scheduled:
                case PumpState.DrainingWithPendingWakeup:
                case PumpState.Stopped:
                    return;
            }
        }
    }

    private void PostDrain()
    {
        bool posted = false;
        Exception? postException = null;
        try
        {
            posted = _dispatcher.TryPost(_drainAction);
        }
        catch (Exception ex)
        {
            postException = ex;
        }

        if (!posted)
        {
            Exception fault = postException ?? new InvalidOperationException(
                "The event dispatcher rejected posting the drain callback.");
            FaultPumpFromWakeup(fault, reportUnhandledException: postException is not null);
        }
    }

    private void Drain()
    {
        if (!TryTransition(from: PumpState.Scheduled, to: PumpState.Draining))
            return;

        if (!_handle.TryAcquire(out var lease))
        {
            ExchangeState(PumpState.Stopped);
            return;
        }

        bool ownsDrainingState = true;
        try
        {
            do
            {
                DrainUntilEmpty(lease.Pointer);
            }
            while (ShouldContinueDraining(ref ownsDrainingState));
        }
        finally
        {
            lease.Dispose();

            if (ownsDrainingState)
                ReleaseDrainingToIdle();
        }
    }

    private void DrainUntilEmpty(mpv_handle* handle)
    {
        while (CurrentState != PumpState.Stopped)
        {
            mpv_event* rawEvent = NativeMethods.mpv_wait_event(handle, timeout: 0);
            if (rawEvent->event_id == mpv_event_id.MPV_EVENT_NONE)
                return;

            DispatchEvent(rawEvent);
        }
    }

    private bool ShouldContinueDraining(ref bool ownsDrainingState)
    {
        if (CurrentState == PumpState.Stopped)
        {
            ownsDrainingState = false;
            return false;
        }

        if (TryTransition(from: PumpState.Draining, to: PumpState.Idle))
        {
            ownsDrainingState = false;
            return false;
        }

        if (TryTransition(from: PumpState.DrainingWithPendingWakeup, to: PumpState.Draining))
            return true;

        ownsDrainingState = false;
        return false;
    }

    private void ReleaseDrainingToIdle()
    {
        while (true)
        {
            PumpState state = CurrentState;
            if (state is not (PumpState.Draining or PumpState.DrainingWithPendingWakeup))
                return;

            if (TryTransition(from: state, to: PumpState.Idle))
                return;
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
            ReportUnhandledException(ex);
        }
    }

    private void FaultPumpFromWakeup(Exception fault, bool reportUnhandledException)
    {
        if (ExchangeState(PumpState.Stopped) == PumpState.Stopped)
            return;

        try
        {
            ThreadPool.UnsafeQueueUserWorkItem(
                static state => state.Pump.CompleteFaultAsync(state.Fault, state.ReportUnhandled),
                (Pump: this, Fault: fault, ReportUnhandled: reportUnhandledException),
                preferLocal: false);
        }
        catch
        {
        }
    }

    private void CompleteFaultAsync(Exception fault, bool reportUnhandled)
    {
        try
        {
            Stop();
        }
        catch
        {
        }

        if (reportUnhandled)
            ReportUnhandledException(fault);

        try
        {
            _sink.OnPumpFaulted(fault);
        }
        catch
        {
        }
    }

    private void ReportUnhandledException(Exception exception)
    {
        try
        {
            _sink.OnUnhandledException(exception);
        }
        catch
        {
        }
    }

    private PumpState CurrentState => (PumpState)Volatile.Read(ref _state);

    private bool TryTransition(PumpState from, PumpState to) =>
        Interlocked.CompareExchange(ref _state, (int)to, (int)from) == (int)from;

    private PumpState ExchangeState(PumpState newState) =>
        (PumpState)Interlocked.Exchange(ref _state, (int)newState);
}
