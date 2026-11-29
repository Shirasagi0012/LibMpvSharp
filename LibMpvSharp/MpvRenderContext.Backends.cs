using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe class MpvOpenGlRenderContext : MpvRenderContext
{
    private GCHandle _procAddressHandle;

    internal MpvOpenGlRenderContext(
        MpvPlayer owner,
        mpv_render_param* parameters,
        bool advancedControl,
        GCHandle procAddressHandle)
        : base(owner, parameters, advancedControl)
    {
        _procAddressHandle = procAddressHandle;
    }

    /// <summary>Sets the display profile used when mpv's icc-profile-auto option is enabled. An empty span clears it.</summary>
    public void SetIccProfile(ReadOnlySpan<byte> iccProfile) => SetGpuIccProfile(iccProfile);

    public void Render(in MpvOpenGlRenderTarget target, in MpvGpuRenderFrameOptions options = default)
    {
        if (target.Framebuffer < 0)
            throw new ArgumentOutOfRangeException(nameof(target), target.Framebuffer, "Framebuffer index cannot be negative.");
        if (target.Width <= 0)
            throw new ArgumentOutOfRangeException(nameof(target), target.Width, "Render target width must be positive.");
        if (target.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(target), target.Height, "Render target height must be positive.");

        var fbo = new mpv_opengl_fbo
        {
            fbo = target.Framebuffer,
            w = target.Width,
            h = target.Height,
            internal_format = target.InternalFormat,
        };

        RenderGpuFrame(mpv_render_param_type.MPV_RENDER_PARAM_OPENGL_FBO, &fbo, in options);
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
        MpvPlayer owner,
        mpv_render_param* parameters,
        bool advancedControl)
        : base(owner, parameters, advancedControl)
    {
    }

    /// <inheritdoc cref="MpvOpenGlRenderContext.SetIccProfile"/>
    public void SetIccProfile(ReadOnlySpan<byte> iccProfile) => SetGpuIccProfile(iccProfile);

    public void Render(in MpvD3d11RenderTarget target, in MpvGpuRenderFrameOptions options = default)
    {
        if (target.Texture == 0)
            throw new ArgumentException("ID3D11Texture2D pointer cannot be zero.", nameof(target));

        var fbo = new mpv_d3d11_fbo { tex = (void*)target.Texture };
        RenderGpuFrame(mpv_render_param_type.MPV_RENDER_PARAM_D3D11_FBO, &fbo, in options);
    }
}

public sealed unsafe class MpvSoftwareRenderContext : MpvRenderContext
{
    internal MpvSoftwareRenderContext(
        MpvPlayer owner,
        mpv_render_param* parameters,
        bool advancedControl)
        : base(owner, parameters, advancedControl)
    {
    }

    public void Render(in MpvSoftwareRenderTarget target, bool disableTargetTimeBlocking = false)
    {
        if (target.Buffer == 0)
            throw new ArgumentException("Target buffer pointer cannot be zero.", nameof(target));

        ValidateGeometry(target.Width, target.Height, target.Stride, target.PixelFormat);
        RenderCore(target.Width, target.Height, target.Stride, target.PixelFormat, (void*)target.Buffer, disableTargetTimeBlocking);
    }

    public void Render(
        int width,
        int height,
        int stride,
        MpvSoftwarePixelFormat pixelFormat,
        Span<byte> destination,
        bool disableTargetTimeBlocking = false)
    {
        ValidateGeometry(width, height, stride, pixelFormat);

        long requiredBytes = (long)stride * height;
        if (destination.Length < requiredBytes)
            throw new ArgumentException($"Destination buffer must be at least {requiredBytes} bytes.", nameof(destination));

        fixed (byte* bufferPtr = destination)
            RenderCore(width, height, stride, pixelFormat, bufferPtr, disableTargetTimeBlocking);
    }

    private void RenderCore(
        int width,
        int height,
        int stride,
        MpvSoftwarePixelFormat pixelFormat,
        void* buffer,
        bool disableTargetTimeBlocking)
    {
        ValidateBufferAlignment(buffer, pixelFormat);

        using NativeOperationScope op = EnterNativeOperation();
        int* size = stackalloc int[2];
        size[0] = width;
        size[1] = height;
        nuint nativeStride = (nuint)stride;
        int block = disableTargetTimeBlocking ? 0 : 1;

        ReadOnlySpan<byte> formatUtf8 = GetNativeFormatUtf8(pixelFormat);
        fixed (byte* formatPtr = formatUtf8)
        {
            mpv_render_param* parameters = stackalloc mpv_render_param[]
            {
                new() { type = mpv_render_param_type.MPV_RENDER_PARAM_SW_SIZE, data = size },
                new() { type = mpv_render_param_type.MPV_RENDER_PARAM_SW_FORMAT, data = formatPtr },
                new() { type = mpv_render_param_type.MPV_RENDER_PARAM_SW_STRIDE, data = &nativeStride },
                new() { type = mpv_render_param_type.MPV_RENDER_PARAM_SW_POINTER, data = buffer },
                new() { type = mpv_render_param_type.MPV_RENDER_PARAM_BLOCK_FOR_TARGET_TIME, data = &block },
                default,
            };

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
