using LibMpv.Interop;

namespace LibMpvSharp;

public abstract unsafe partial class MpvRenderContext : IDisposable
{
    private readonly MpvPlayer _owner;
    private readonly Lock _nativeLock = new();

    private volatile mpv_render_context* _ctx;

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

    /// <summary>
    /// Enables render-thread work requested by the playback core. Register updates immediately
    /// and service each wake with <see cref="Update"/>, even without a new frame. The render
    /// thread must never wait for synchronous playback core operations.
    /// </summary>
    public bool AdvancedControl { get; }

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

            ReplaceUpdateSignal(null, null);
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
}
