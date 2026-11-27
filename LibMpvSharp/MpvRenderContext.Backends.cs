using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe class MpvOpenGlRenderContext : MpvRenderContext
{
    private GCHandle _procAddressHandle;

    internal MpvOpenGlRenderContext(
        MpvClient owner,
        SafeMpvHandle clientHandle,
        mpv_render_context* nativeContext,
        bool advancedControl,
        GCHandle procAddressHandle)
        : base(owner, clientHandle, nativeContext, advancedControl)
    {
        _procAddressHandle = procAddressHandle;
    }

    public void Render(in MpvOpenGlRenderTarget target, in MpvRenderFrameOptions options = default)
    {
        if (target.Framebuffer < 0)
            throw new ArgumentOutOfRangeException(nameof(target), target.Framebuffer, "Framebuffer index cannot be negative.");
        if (target.Width <= 0)
            throw new ArgumentOutOfRangeException(nameof(target), target.Width, "Render target width must be positive.");
        if (target.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(target), target.Height, "Render target height must be positive.");

        ValidateFrameOptions(in options);

        using NativeOperationScope op = EnterNativeOperation();
        var fbo = new mpv_opengl_fbo
        {
            fbo = target.Framebuffer,
            w = target.Width,
            h = target.Height,
            internal_format = target.InternalFormat,
        };

        int flipY = 0;
        int depth = 0;
        int block = 1;

        mpv_render_param* parameters = stackalloc mpv_render_param[5];
        int index = 0;
        parameters[index++] = new mpv_render_param
        {
            type = mpv_render_param_type.MPV_RENDER_PARAM_OPENGL_FBO,
            data = &fbo,
        };
        index = AppendCommonFrameParams(parameters, index, in options, &flipY, &depth, &block);
        parameters[index] = default;

        int rc = NativeMethods.mpv_render_context_render(op.Context, parameters);
        MpvException.ThrowIfFailed(rc, nameof(Render));
    }

    private protected override void DisposeBackendResources()
    {
        if (_procAddressHandle.IsAllocated)
            _procAddressHandle.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void* OnNativeGetProcAddress(void* ctx, sbyte* name)
    {
        try
        {
            if (ctx is null || name is null)
                return null;

            var handle = GCHandle.FromIntPtr((nint)ctx);
            if (handle.Target is Func<string, nint> resolver)
            {
                string procName = MpvMarshaling.DecodeUtf8(name);
                return (void*)resolver(procName);
            }
        }
        catch
        {
        }

        return null;
    }
}

public sealed unsafe class MpvD3d11RenderContext : MpvRenderContext
{
    internal MpvD3d11RenderContext(
        MpvClient owner,
        SafeMpvHandle clientHandle,
        mpv_render_context* nativeContext,
        bool advancedControl)
        : base(owner, clientHandle, nativeContext, advancedControl)
    {
    }

    public void Render(in MpvD3d11RenderTarget target, in MpvRenderFrameOptions options = default)
    {
        if (target.Texture == 0)
            throw new ArgumentException("ID3D11Texture2D pointer cannot be zero.", nameof(target));

        ValidateFrameOptions(in options);

        using NativeOperationScope op = EnterNativeOperation();
        var fbo = new mpv_d3d11_fbo
        {
            tex = (void*)target.Texture,
        };

        int flipY = 0;
        int depth = 0;
        int block = 1;

        mpv_render_param* parameters = stackalloc mpv_render_param[5];
        int index = 0;
        parameters[index++] = new mpv_render_param
        {
            type = mpv_render_param_type.MPV_RENDER_PARAM_D3D11_FBO,
            data = &fbo,
        };
        index = AppendCommonFrameParams(parameters, index, in options, &flipY, &depth, &block);
        parameters[index] = default;

        int rc = NativeMethods.mpv_render_context_render(op.Context, parameters);
        MpvException.ThrowIfFailed(rc, nameof(Render));
    }
}

public sealed unsafe class MpvSoftwareRenderContext : MpvRenderContext
{
    internal MpvSoftwareRenderContext(
        MpvClient owner,
        SafeMpvHandle clientHandle,
        mpv_render_context* nativeContext,
        bool advancedControl)
        : base(owner, clientHandle, nativeContext, advancedControl)
    {
    }

    public void Render(in MpvSoftwareRenderTarget target, in MpvRenderFrameOptions options = default)
    {
        if (target.Buffer == 0)
            throw new ArgumentException("Target buffer pointer cannot be zero.", nameof(target));

        RenderCore(target.Width, target.Height, target.Stride, target.PixelFormat, (void*)target.Buffer, in options);
    }

    public void Render(
        int width,
        int height,
        int stride,
        MpvSoftwarePixelFormat pixelFormat,
        Span<byte> destination,
        in MpvRenderFrameOptions options = default)
    {
        ValidateGeometry(width, height, stride, pixelFormat);

        long requiredBytes = (long)stride * height;
        if (destination.Length < requiredBytes)
            throw new ArgumentException($"Destination buffer must be at least {requiredBytes} bytes.", nameof(destination));

        fixed (byte* bufferPtr = destination)
            RenderCore(width, height, stride, pixelFormat, bufferPtr, in options);
    }

    private void RenderCore(
        int width,
        int height,
        int stride,
        MpvSoftwarePixelFormat pixelFormat,
        void* buffer,
        in MpvRenderFrameOptions options)
    {
        ValidateGeometry(width, height, stride, pixelFormat);
        ValidateBufferAlignment(buffer, pixelFormat);
        ValidateFrameOptions(in options);

        using NativeOperationScope op = EnterNativeOperation();
        int* size = stackalloc int[2];
        size[0] = width;
        size[1] = height;
        nuint nativeStride = (nuint)stride;
        int block = 0;

        ReadOnlySpan<byte> formatUtf8 = GetNativeFormatUtf8(pixelFormat);
        fixed (byte* formatPtr = formatUtf8)
        {
            mpv_render_param* parameters = stackalloc mpv_render_param[6];
            int index = 0;
            parameters[index++] = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_SW_SIZE,
                data = size,
            };
            parameters[index++] = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_SW_FORMAT,
                data = formatPtr,
            };
            parameters[index++] = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_SW_STRIDE,
                data = &nativeStride,
            };
            parameters[index++] = new mpv_render_param
            {
                type = mpv_render_param_type.MPV_RENDER_PARAM_SW_POINTER,
                data = buffer,
            };

            if (options.DisableTargetTimeBlocking)
            {
                parameters[index++] = new mpv_render_param
                {
                    type = mpv_render_param_type.MPV_RENDER_PARAM_BLOCK_FOR_TARGET_TIME,
                    data = &block,
                };
            }

            parameters[index] = default;

            int rc = NativeMethods.mpv_render_context_render(op.Context, parameters);
            MpvException.ThrowIfFailed(rc, nameof(Render));
        }
    }

    private static void ValidateGeometry(int width, int height, int stride, MpvSoftwarePixelFormat pixelFormat)
    {
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be positive.");
        if (height <= 0)
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be positive.");

        int bytesPerPixel = pixelFormat == MpvSoftwarePixelFormat.Rgb24 ? 3 : 4;
        long minStride = (long)width * bytesPerPixel;
        if (stride < minStride)
            throw new ArgumentOutOfRangeException(nameof(stride), stride, $"Stride must be at least {minStride} bytes.");
        if (stride % bytesPerPixel != 0)
            throw new ArgumentOutOfRangeException(nameof(stride), stride, $"Stride must be a multiple of {bytesPerPixel} bytes for {pixelFormat}.");
    }

    private static void ValidateBufferAlignment(void* buffer, MpvSoftwarePixelFormat pixelFormat)
    {
        if (pixelFormat != MpvSoftwarePixelFormat.Rgb24 && ((nuint)buffer & 3) != 0)
            throw new ArgumentException($"Destination buffer address must be 4-byte aligned for {pixelFormat}.", nameof(buffer));
    }

    private static ReadOnlySpan<byte> GetNativeFormatUtf8(MpvSoftwarePixelFormat format) =>
        format switch
        {
            MpvSoftwarePixelFormat.Bgr0 => "bgr0\0"u8,
            MpvSoftwarePixelFormat.Rgb0 => "rgb0\0"u8,
            MpvSoftwarePixelFormat.ZeroBgr => "0bgr\0"u8,
            MpvSoftwarePixelFormat.ZeroRgb => "0rgb\0"u8,
            MpvSoftwarePixelFormat.Rgb24 => "rgb24\0"u8,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported software pixel format."),
        };
}
