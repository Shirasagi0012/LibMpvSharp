using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public abstract unsafe class MpvRenderContext : IDisposable
{
    private readonly MpvPlayer _owner;
    private readonly Lock _nativeLock = new();

    private volatile mpv_render_context* _ctx;
    private GCHandle _updateCallbackHandle;

    private protected MpvRenderContext(
        MpvPlayer owner,
        mpv_render_param* parameters,
        bool advancedControl)
    {
        _owner = owner;
        _ctx = owner.CreateNativeRenderContext(parameters);
        AdvancedControl = advancedControl;
    }

    public bool IsDisposed => _ctx is null;

    public bool AdvancedControl { get; }

    /// <summary>
    /// Registers or clears the libmpv render update callback.
    /// The callback runs on an arbitrary foreign libmpv thread and must be non-blocking
    /// and must never invoke any libmpv API. Pass <see langword="null"/> to unregister.
    /// </summary>
    public void SetUpdateCallback(Action? callback) =>
        SetUpdateCallbackCore(callback, dispatcher: null);

    /// <summary>
    /// Registers an update callback whose notifications are coalesced and serialized
    /// asynchronously onto <paramref name="dispatcher"/> (at most one callback runs at a time).
    /// </summary>
    public void SetUpdateCallback(IMpvEventDispatcher dispatcher, Action callback)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(callback);

        SetUpdateCallbackCore(callback, dispatcher);
    }

    public MpvRenderUpdateFlags Update()
    {
        using NativeOperationScope op = EnterNativeOperation();
        ulong flags = NativeMethods.mpv_render_context_update(op.Context);
        return (MpvRenderUpdateFlags)flags;
    }

    public void ReportSwap()
    {
        using NativeOperationScope op = EnterNativeOperation();
        NativeMethods.mpv_render_context_report_swap(op.Context);
    }

    public bool TryGetNextFrameInfo(out MpvRenderFrameInfo frameInfo)
    {
        using NativeOperationScope op = EnterNativeOperation();
        mpv_render_frame_info nativeInfo = default;

        var param = new mpv_render_param
        {
            type = mpv_render_param_type.MPV_RENDER_PARAM_NEXT_FRAME_INFO,
            data = &nativeInfo,
        };

        int rc = NativeMethods.mpv_render_context_get_info(op.Context, param);
        if (rc < 0)
        {
            frameInfo = default;
            return false;
        }

        // The pinned libmpv copies vo_frame.pts (nanoseconds) into target_time.
        long targetTimeUs = nativeInfo.target_time / 1_000;
        frameInfo = new MpvRenderFrameInfo((MpvRenderFrameInfoFlags)nativeInfo.flags, targetTimeUs);
        return true;
    }

    public void SetIccProfile(ReadOnlySpan<byte> iccProfile)
    {
        using NativeOperationScope op = EnterNativeOperation();
        byte dummy = 0;

        fixed (byte* dataPtr = iccProfile)
        {
            var byteArray = new mpv_byte_array
            {
                data = iccProfile.IsEmpty ? &dummy : dataPtr,
                size = (nuint)iccProfile.Length,
            };

            var param = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_ICC_PROFILE,
                data = &byteArray,
            };

            int rc = NativeMethods.mpv_render_context_set_parameter(op.Context, param);
            MpvException.ThrowIfFailed(rc, nameof(SetIccProfile));
        }
    }

    public void SkipRender(bool disableTargetTimeBlocking = false)
    {
        using NativeOperationScope op = EnterNativeOperation();
        int skip = 1;
        int block = disableTargetTimeBlocking ? 0 : 1;

        mpv_render_param* parameters = stackalloc mpv_render_param[3];
        parameters[0] = new mpv_render_param
        {
            type = mpv_render_param_type.MPV_RENDER_PARAM_SKIP_RENDERING,
            data = &skip,
        };
        parameters[1] = new mpv_render_param
        {
            type = mpv_render_param_type.MPV_RENDER_PARAM_BLOCK_FOR_TARGET_TIME,
            data = &block,
        };
        parameters[2] = default;

        int rc = NativeMethods.mpv_render_context_render(op.Context, parameters);
        MpvException.ThrowIfFailed(rc, nameof(SkipRender));
    }

    /// <summary>Frees the native renderer. For OpenGL, make its original GL context current before calling.</summary>
    public void Dispose()
    {
        lock (_nativeLock)
        {
            if (_ctx is null)
                return;

            ReplaceUpdateCallback(null);
            NativeMethods.mpv_render_context_free(_ctx);
            DisposeBackendResources();
            _ctx = null;
            _owner.ReleaseRenderContextSlot();
        }
    }

    private protected NativeOperationScope EnterNativeOperation()
    {
        Lock.Scope lockScope = _nativeLock.EnterScope();
        mpv_render_context* ctx = _ctx;
        if (ctx is null)
        {
            lockScope.Dispose();
            throw new ObjectDisposedException(GetType().Name);
        }

        return new NativeOperationScope(ctx, lockScope);
    }

    private protected ref struct NativeOperationScope : IDisposable
    {
        private Lock.Scope _lockScope;

        public mpv_render_context* Context { get; }

        internal NativeOperationScope(mpv_render_context* context, Lock.Scope lockScope)
        {
            Context = context;
            _lockScope = lockScope;
        }

        public void Dispose() => _lockScope.Dispose();
    }

    private protected virtual void DisposeBackendResources()
    {
    }

    private protected static void ValidateFrameOptions(in MpvRenderFrameOptions options)
    {
        if (options.Depth < 0)
            throw new ArgumentOutOfRangeException(nameof(options), options.Depth, "Surface depth cannot be negative.");
    }

    private protected static int AppendCommonFrameParams(
        mpv_render_param* parameters,
        int index,
        in MpvRenderFrameOptions options,
        int* flipYStorage,
        int* depthStorage,
        int* blockStorage)
    {
        if (options.FlipY)
        {
            *flipYStorage = 1;
            parameters[index++] = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_FLIP_Y,
                data = flipYStorage,
            };
        }

        if (options.Depth > 0)
        {
            *depthStorage = options.Depth;
            parameters[index++] = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_DEPTH,
                data = depthStorage,
            };
        }

        if (options.DisableTargetTimeBlocking)
        {
            *blockStorage = 0;
            parameters[index++] = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_BLOCK_FOR_TARGET_TIME,
                data = blockStorage,
            };
        }

        return index;
    }

    private void SetUpdateCallbackCore(Action? callback, IMpvEventDispatcher? dispatcher)
    {
        lock (_nativeLock)
        {
            ObjectDisposedException.ThrowIf(_ctx is null, this);
            ReplaceUpdateCallback(callback is null ? null : new UpdateCallbackState(callback, dispatcher));
        }
    }

    private void ReplaceUpdateCallback(UpdateCallbackState? state)
    {
        GCHandle previous = _updateCallbackHandle;
        GCHandle next = state is null ? default : GCHandle.Alloc(state);
        if (previous.IsAllocated)
            ((UpdateCallbackState)previous.Target!).Detach();

        NativeMethods.mpv_render_context_set_update_callback(
            _ctx, state is null ? null : &OnNativeUpdateCallback, (void*)GCHandle.ToIntPtr(next));
        _updateCallbackHandle = next;
        if (previous.IsAllocated)
            previous.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeUpdateCallback(void* userdata)
    {
        try
        {
            if (userdata is null)
                return;

            var handle = GCHandle.FromIntPtr((nint)userdata);
            if (handle.Target is UpdateCallbackState state)
                state.OnNativeUpdate();
        }
        catch
        {
        }
    }

    internal sealed class UpdateCallbackState
    {
        private const int StateIdle = 0;
        private const int StateScheduled = 1;
        private const int StateRunning = 2;
        private const int StateRunningWithPending = 3;
        private const int StateDetached = 4;

        private readonly Action _callback;
        private readonly IMpvEventDispatcher? _dispatcher;
        private readonly Action? _dispatchAction;
        private int _state = StateIdle;

        public UpdateCallbackState(Action callback, IMpvEventDispatcher? dispatcher)
        {
            _callback = callback;
            _dispatcher = dispatcher;
            if (dispatcher is not null)
                _dispatchAction = ExecuteDispatched;
        }

        public void OnNativeUpdate()
        {
            if (_dispatcher is null)
            {
                if (Volatile.Read(ref _state) != StateDetached)
                    _callback();
                return;
            }

            while (true)
            {
                int state = Volatile.Read(ref _state);
                switch (state)
                {
                    case StateIdle:
                        if (Interlocked.CompareExchange(ref _state, StateScheduled, StateIdle) == StateIdle)
                        {
                            PostExecution();
                            return;
                        }
                        break;

                    case StateRunning:
                        if (Interlocked.CompareExchange(ref _state, StateRunningWithPending, StateRunning) == StateRunning)
                            return;
                        break;

                    case StateScheduled:
                    case StateRunningWithPending:
                    case StateDetached:
                        return;
                }
            }
        }

        public void Detach() => Interlocked.Exchange(ref _state, StateDetached);

        private void PostExecution()
        {
            bool posted = false;
            try
            {
                posted = _dispatcher!.TryPost(_dispatchAction!);
            }
            catch
            {
            }

            if (!posted)
                Interlocked.CompareExchange(ref _state, StateIdle, StateScheduled);
        }

        private void ExecuteDispatched()
        {
            if (Interlocked.CompareExchange(ref _state, StateRunning, StateScheduled) != StateScheduled)
                return;

            try
            {
                _callback();
            }
            finally
            {
                FinishExecution();
            }
        }

        private void FinishExecution()
        {
            while (true)
            {
                int state = Volatile.Read(ref _state);
                switch (state)
                {
                    case StateRunning:
                        if (Interlocked.CompareExchange(ref _state, StateIdle, StateRunning) == StateRunning)
                            return;
                        break;

                    case StateRunningWithPending:
                        if (Interlocked.CompareExchange(ref _state, StateScheduled, StateRunningWithPending) == StateRunningWithPending)
                        {
                            PostExecution();
                            return;
                        }
                        break;

                    default:
                        return;
                }
            }
        }
    }
}
