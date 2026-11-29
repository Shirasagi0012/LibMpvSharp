using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvPlayer
{
    private bool _hasRenderContext;

    public MpvOpenGlRenderContext CreateOpenGlRenderContext(MpvOpenGlInitOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateRenderer(options.Renderer);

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

                return new MpvOpenGlRenderContext(this, parameters, options.AdvancedControl, procAddressHandle);
            }
        }
        catch
        {
            procAddressHandle.Free();
            throw;
        }
    }

    public MpvD3d11RenderContext CreateD3d11RenderContext(MpvD3d11InitOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateRenderer(options.Renderer);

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

            return new MpvD3d11RenderContext(this, parameters, options.AdvancedControl);
        }
    }

    public MpvSoftwareRenderContext CreateSoftwareRenderContext(MpvSoftwareInitOptions? options = null)
    {
        bool advancedControl = options?.AdvancedControl ?? false;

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

            return new MpvSoftwareRenderContext(this, parameters, advancedControl);
        }
    }

    internal mpv_render_context* CreateNativeRenderContext(mpv_render_param* parameters)
    {
        lock (_lifecycleLock)
        {
            ThrowIfDisposed();
            ThrowIfRenderContextActive();
            _hasRenderContext = true;
        }

        // The slot keeps the core alive while libmpv calls the host's GL resolver.
        try
        {
            mpv_render_context* context = null;
            int rc = NativeMethods.mpv_render_context_create(&context, (mpv_handle*)_handle.DangerousGetHandle(), parameters);
            MpvException.ThrowIfFailed(rc, nameof(NativeMethods.mpv_render_context_create));
            if (context is null)
                throw new MpvException(MpvError.Generic, "mpv_render_context_create returned a null context.");

            return context;
        }
        catch
        {
            ReleaseRenderContextSlot();
            throw;
        }
    }

    private void ThrowIfRenderContextActive()
    {
        if (_hasRenderContext)
            throw new InvalidOperationException("A render context is being created or is still active. Dispose it on its rendering host first.");
    }

    internal void ReleaseRenderContextSlot()
    {
        lock (_lifecycleLock)
            _hasRenderContext = false;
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
