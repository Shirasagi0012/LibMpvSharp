using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public abstract unsafe partial class MpvRenderContext
{
    private GCHandle _updateSignal;
    private DispatchedUpdates? _dispatchedUpdates;

    /// <summary>
    /// Signals the supplied event whenever libmpv requests an update, including immediately on registration.
    /// Keep the event open until this registration is replaced or the context is disposed.
    /// Pass null to remove either kind of update registration.
    /// </summary>
    public void SetUpdateSignal(EventWaitHandle? signal)
    {
        lock (_nativeLock)
        {
            ObjectDisposedException.ThrowIf(_ctx is null, this);
            if (signal != null) ObjectDisposedException.ThrowIf(signal.SafeWaitHandle.IsClosed, signal);
            ReplaceUpdateSignal(signal, null);
        }
    }

    /// <summary>
    /// Dispatches coalesced update notifications asynchronously. The returned task faults if the
    /// dispatcher rejects or throws, or if the callback throws. Replacing or clearing the registration,
    /// or disposing the context, stops further notifications and completes the task after a running callback exits.
    /// </summary>
    public Task SetUpdateCallback(IMpvEventDispatcher dispatcher, Action callback)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(callback);
        lock (_nativeLock)
        {
            ObjectDisposedException.ThrowIf(_ctx is null, this);
            var updates = new DispatchedUpdates(dispatcher, callback);
            ReplaceUpdateSignal(updates.Signal, updates);
            return updates.Completion;
        }
    }

    private void ReplaceUpdateSignal(EventWaitHandle? signal, DispatchedUpdates? updates)
    {
        GCHandle next = default;
        try
        {
            if (signal != null) next = GCHandle.Alloc(signal);
            NativeMethods.mpv_render_context_set_update_callback(_ctx,
                signal == null ? null : &OnNativeUpdate, (void*)GCHandle.ToIntPtr(next));
        }
        catch
        {
            if (next.IsAllocated) next.Free();
            updates?.Dispose();
            throw;
        }

        // libmpv serializes replacement with all in-flight native callbacks.
        if (_updateSignal.IsAllocated) _updateSignal.Free();
        _dispatchedUpdates?.Dispose();
        _updateSignal = next;
        _dispatchedUpdates = updates;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeUpdate(void* userdata)
    {
        try { ((EventWaitHandle)GCHandle.FromIntPtr((nint)userdata).Target!).Set(); }
        catch (Exception) { } // A borrowed event may have been closed in violation of the registration contract.
    }

    internal sealed class DispatchedUpdates : IDisposable
    {
        private enum State { Idle, Posted, Running, RunningWithPending, Stopped }

        private readonly IMpvEventDispatcher _dispatcher;
        private readonly Action _callback;
        private readonly Action _run;
        private readonly RegisteredWaitHandle _wait;
        private readonly Lock _gate = new();
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private State _state;
        private int _activeCalls;
        private Exception? _failure;

        internal AutoResetEvent Signal { get; } = new(false);
        internal Task Completion => _completion.Task;

        internal DispatchedUpdates(IMpvEventDispatcher dispatcher, Action callback)
        {
            _dispatcher = dispatcher;
            _callback = callback;
            _run = Run;
            _wait = ThreadPool.UnsafeRegisterWaitForSingleObject(Signal,
                static (state, _) => ((DispatchedUpdates)state!).Notify(), this, Timeout.Infinite, executeOnlyOnce: false);
        }

        internal void Notify()
        {
            lock (_gate)
            {
                if (_state == State.Running) _state = State.RunningWithPending;
                if (_state != State.Idle) return;
                _state = State.Posted;
            }
            Post();
        }

        private void Post()
        {
            lock (_gate)
            {
                if (_state != State.Posted) return;
                _activeCalls++;
            }
            try
            {
                if (!_dispatcher.TryPost(_run))
                    Stop(new InvalidOperationException("The dispatcher rejected the render update callback."));
            }
            catch (Exception error) { Stop(error); }
            finally { lock (_gate) FinishCall(); }
        }

        private void Run()
        {
            lock (_gate)
            {
                if (_state != State.Posted) return;
                _state = State.Running;
                _activeCalls++;
            }
            try { _callback(); }
            catch (Exception error) { Stop(error); }

            lock (_gate)
            {
                FinishCall();
                if (_state == State.Stopped) return;
                if (_state == State.Running)
                {
                    _state = State.Idle;
                    return;
                }
                _state = State.Posted;
            }
            Post();
        }

        private void Stop(Exception? error = null)
        {
            lock (_gate)
            {
                _failure ??= error;
                if (_state != State.Stopped)
                {
                    _state = State.Stopped;
                    _wait.Unregister(null);
                }
                if (_activeCalls == 0) Complete();
            }
        }

        private void FinishCall()
        {
            _activeCalls--;
            if (_activeCalls == 0 && _state == State.Stopped) Complete();
        }

        private void Complete()
        {
            if (_failure != null) _completion.TrySetException(_failure);
            else _completion.TrySetResult();
        }

        public void Dispose()
        {
            Stop();
            Signal.Dispose();
        }
    }
}
