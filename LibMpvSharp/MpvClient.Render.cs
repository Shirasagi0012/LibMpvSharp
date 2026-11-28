using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvClient
{
    internal bool FrameTargetsUseNanoseconds { get; private set; }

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

    public MpvOpenGlRenderContext CreateOpenGlRenderContext(MpvOpenGlInitOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateRenderer(options.Renderer);

        AcquireRenderContextSlotAndHandleRef();
        GCHandle procAddressHandle = GCHandle.Alloc(options.GetProcAddress, GCHandleType.Normal);

        try
        {
            var glInit = new mpv_opengl_init_params
            {
                get_proc_address = &MpvOpenGlRenderContext.OnNativeGetProcAddress,
                get_proc_address_ctx = (void*)GCHandle.ToIntPtr(procAddressHandle),
            };
            int advancedControl = options.AdvancedControl ? 1 : 0;

            fixed (byte* apiTypePtr = "opengl\0"u8)
            fixed (byte* rendererPtr = GetNativeRendererUtf8(options.Renderer))
            {
                mpv_render_param* parameters = stackalloc mpv_render_param[7];
                int index = 0;

                parameters[index++] = new mpv_render_param
                {
                    type = mpv_render_param_type.MPV_RENDER_PARAM_API_TYPE,
                    data = apiTypePtr,
                };
                parameters[index++] = new mpv_render_param
                {
                    type = mpv_render_param_type.MPV_RENDER_PARAM_OPENGL_INIT_PARAMS,
                    data = &glInit,
                };

                if (options.Renderer != MpvVideoRenderer.Auto)
                {
                    parameters[index++] = new mpv_render_param
                    {
                        type = mpv_render_param_type.MPV_RENDER_PARAM_RENDERER,
                        data = rendererPtr,
                    };
                }

                if (options.AdvancedControl)
                {
                    parameters[index++] = new mpv_render_param
                    {
                        type = mpv_render_param_type.MPV_RENDER_PARAM_ADVANCED_CONTROL,
                        data = &advancedControl,
                    };
                }

                if (options.X11Display != 0)
                {
                    parameters[index++] = new mpv_render_param
                    {
                        type = mpv_render_param_type.MPV_RENDER_PARAM_X11_DISPLAY,
                        data = (void*)options.X11Display,
                    };
                }

                if (options.WaylandDisplay != 0)
                {
                    parameters[index++] = new mpv_render_param
                    {
                        type = mpv_render_param_type.MPV_RENDER_PARAM_WL_DISPLAY,
                        data = (void*)options.WaylandDisplay,
                    };
                }

                parameters[index] = default;

                mpv_render_context* nativeCtx = CreateNativeRenderContext(parameters, nameof(CreateOpenGlRenderContext));
                return new MpvOpenGlRenderContext(this, _handle, nativeCtx, options.AdvancedControl, procAddressHandle);
            }
        }
        catch
        {
            if (procAddressHandle.IsAllocated)
                procAddressHandle.Free();

            ReleaseRenderContextSlot();
            _handle.ReleaseRef();
            throw;
        }
    }

    public MpvD3d11RenderContext CreateD3d11RenderContext(MpvD3d11InitOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateRenderer(options.Renderer);

        AcquireRenderContextSlotAndHandleRef();

        try
        {
            var d3d11Init = new mpv_d3d11_init_params
            {
                device = (void*)options.Device,
            };
            int advancedControl = options.AdvancedControl ? 1 : 0;

            fixed (byte* apiTypePtr = "d3d11\0"u8)
            fixed (byte* rendererPtr = GetNativeRendererUtf8(options.Renderer))
            {
                mpv_render_param* parameters = stackalloc mpv_render_param[5];
                int index = 0;

                parameters[index++] = new mpv_render_param
                {
                    type = mpv_render_param_type.MPV_RENDER_PARAM_API_TYPE,
                    data = apiTypePtr,
                };
                parameters[index++] = new mpv_render_param
                {
                    type = mpv_render_param_type.MPV_RENDER_PARAM_D3D11_INIT_PARAMS,
                    data = &d3d11Init,
                };

                if (options.Renderer != MpvVideoRenderer.Auto)
                {
                    parameters[index++] = new mpv_render_param
                    {
                        type = mpv_render_param_type.MPV_RENDER_PARAM_RENDERER,
                        data = rendererPtr,
                    };
                }

                if (options.AdvancedControl)
                {
                    parameters[index++] = new mpv_render_param
                    {
                        type = mpv_render_param_type.MPV_RENDER_PARAM_ADVANCED_CONTROL,
                        data = &advancedControl,
                    };
                }

                parameters[index] = default;

                mpv_render_context* nativeCtx = CreateNativeRenderContext(parameters, nameof(CreateD3d11RenderContext));
                return new MpvD3d11RenderContext(this, _handle, nativeCtx, options.AdvancedControl);
            }
        }
        catch
        {
            ReleaseRenderContextSlot();
            _handle.ReleaseRef();
            throw;
        }
    }

    public MpvSoftwareRenderContext CreateSoftwareRenderContext(MpvSoftwareInitOptions? options = null)
    {
        bool advancedControl = options?.AdvancedControl ?? false;

        AcquireRenderContextSlotAndHandleRef();

        try
        {
            int adv = advancedControl ? 1 : 0;

            fixed (byte* apiTypePtr = "sw\0"u8)
            {
                mpv_render_param* parameters = stackalloc mpv_render_param[3];
                int index = 0;

                parameters[index++] = new mpv_render_param
                {
                    type = mpv_render_param_type.MPV_RENDER_PARAM_API_TYPE,
                    data = apiTypePtr,
                };

                if (advancedControl)
                {
                    parameters[index++] = new mpv_render_param
                    {
                        type = mpv_render_param_type.MPV_RENDER_PARAM_ADVANCED_CONTROL,
                        data = &adv,
                    };
                }

                parameters[index] = default;

                mpv_render_context* nativeCtx = CreateNativeRenderContext(parameters, nameof(CreateSoftwareRenderContext));
                return new MpvSoftwareRenderContext(this, _handle, nativeCtx, advancedControl);
            }
        }
        catch
        {
            ReleaseRenderContextSlot();
            _handle.ReleaseRef();
            throw;
        }
    }

    internal void ReleaseRenderContextSlot() => _coreTracker.ReleaseRenderContextSlot();

    private void AcquireRenderContextSlotAndHandleRef()
    {
        int state = Volatile.Read(ref _lifecycleState);
        ObjectDisposedException.ThrowIf(state == StateDisposed, this);

        if (state == StateFaulted)
            throw new InvalidOperationException("MpvClient initialization failed and this instance can no longer be used.");

        if (state != StateInitialized)
            throw new InvalidOperationException("MpvClient must be initialized before creating a render context.");

        if (!_coreTracker.TryAcquireRenderContextSlot())
            throw new InvalidOperationException("Only one active MpvRenderContext is allowed per mpv core.");

        if (!_handle.TryAddRef())
        {
            ReleaseRenderContextSlot();
            throw new ObjectDisposedException(nameof(MpvClient));
        }
    }

    private mpv_render_context* CreateNativeRenderContext(mpv_render_param* parameters, string operationName)
    {
        // Read client properties before creating the render context, outside the render loop.
        TryGetPropertyString("mpv-version", out var version);
        FrameTargetsUseNanoseconds = HasNanosecondFrameTargets(version);

        mpv_render_context* nativeCtx = null;
        int rc = NativeMethods.mpv_render_context_create(&nativeCtx, (mpv_handle*)_handle.DangerousGetHandle(), parameters);
        MpvException.ThrowIfFailed(rc, operationName);

        if (nativeCtx is null)
            throw new MpvException(MpvError.Generic, $"{operationName} returned a null mpv_render_context.");

        return nativeCtx;
    }

    internal static bool HasNanosecondFrameTargets(string? mpvVersion)
    {
        // mpv c82c55b4b9 changed vo_frame.pts to ns. These builds expose it directly
        // as target_time. For other builds follow render.h's mpv_get_time_us contract.
        if (mpvVersion is null || !mpvVersion.StartsWith("mpv ", StringComparison.Ordinal))
            return false;

        var version = mpvVersion.AsSpan(4).TrimStart('v');
        return version is "0.37.0" or "0.38.0" or "0.39.0" or "0.40.0" or "0.41.0" or "0.42.0"
            or "0.42.0-dev-g1eab28e7b";
    }

    private static void ValidateRenderer(MpvVideoRenderer renderer)
    {
        if (!Enum.IsDefined(renderer))
            throw new ArgumentOutOfRangeException(nameof(renderer), renderer, "Unsupported video renderer.");
    }

    private static ReadOnlySpan<byte> GetNativeRendererUtf8(MpvVideoRenderer renderer) =>
        renderer switch
        {
            MpvVideoRenderer.GpuNext => "gpu-next\0"u8,
            MpvVideoRenderer.Gpu => "gpu\0"u8,
            _ => default,
        };
}
