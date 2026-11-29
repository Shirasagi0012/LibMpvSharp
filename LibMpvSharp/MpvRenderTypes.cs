using LibMpv.Interop;

namespace LibMpvSharp;

public enum MpvVideoRenderer
{
    Auto = 0,
    GpuNext = 1,
    Gpu = 2,
}

[Flags]
public enum MpvRenderUpdateFlags : ulong
{
    None = 0,
    Frame = mpv_render_context_flag.MPV_RENDER_UPDATE_FRAME,
}

[Flags]
public enum MpvRenderFrameInfoFlags : ulong
{
    None = 0,
    Present = mpv_render_frame_info_flag.MPV_RENDER_FRAME_INFO_PRESENT,
    Redraw = mpv_render_frame_info_flag.MPV_RENDER_FRAME_INFO_REDRAW,
    Repeat = mpv_render_frame_info_flag.MPV_RENDER_FRAME_INFO_REPEAT,
    BlockVsync = mpv_render_frame_info_flag.MPV_RENDER_FRAME_INFO_BLOCK_VSYNC,
}

/// <param name="Flags">Flags describing the pending frame.</param>
/// <param name="TargetTimeMicroseconds">Absolute display time on the <see cref="MpvClient.GetTimeMicroseconds"/>
/// clock, or zero when the frame has no target time.</param>
public readonly record struct MpvRenderFrameInfo(
    MpvRenderFrameInfoFlags Flags,
    long TargetTimeMicroseconds)
{
    public bool HasFrame => (Flags & MpvRenderFrameInfoFlags.Present) != 0;

    public bool IsRedraw => (Flags & MpvRenderFrameInfoFlags.Redraw) != 0;

    public bool IsRepeat => (Flags & MpvRenderFrameInfoFlags.Repeat) != 0;

    public bool ShouldBlockVsync => (Flags & MpvRenderFrameInfoFlags.BlockVsync) != 0;
}

/// <summary>Per-frame output settings for the OpenGL and Direct3D 11 renderers.</summary>
public readonly record struct MpvGpuRenderFrameOptions
{
    public bool FlipY { get; init; }

    /// <summary>Bits per color channel. Leave at zero to use the backend's default.</summary>
    public int Depth { get; init; }

    public bool DisableTargetTimeBlocking { get; init; }
}

public enum MpvSoftwarePixelFormat
{
    Bgr0 = 0,
    Rgb0 = 1,
    ZeroBgr = 2,
    ZeroRgb = 3,
    Rgb24 = 4,
}

public sealed class MpvOpenGlInitOptions
{
    public MpvOpenGlInitOptions(Func<string, nint> getProcAddress)
    {
        ArgumentNullException.ThrowIfNull(getProcAddress);
        GetProcAddress = getProcAddress;
    }

    public Func<string, nint> GetProcAddress { get; }

    public MpvVideoRenderer Renderer { get; init; } = MpvVideoRenderer.Auto;

    /// <inheritdoc cref="MpvRenderContext.AdvancedControl"/>
    public bool AdvancedControl { get; init; }

    public nint X11Display { get; init; }

    public nint WaylandDisplay { get; init; }
}

public readonly record struct MpvOpenGlRenderTarget(
    int Framebuffer,
    int Width,
    int Height,
    int InternalFormat = 0);

public sealed class MpvD3d11InitOptions
{
    public MpvD3d11InitOptions(nint device)
    {
        if (device == 0)
            throw new ArgumentException("ID3D11Device pointer cannot be zero.", nameof(device));

        Device = device;
    }

    public nint Device { get; }

    public MpvVideoRenderer Renderer { get; init; } = MpvVideoRenderer.Auto;

    /// <inheritdoc cref="MpvRenderContext.AdvancedControl"/>
    public bool AdvancedControl { get; init; }
}

public readonly record struct MpvD3d11RenderTarget(nint Texture);

public sealed class MpvSoftwareInitOptions
{
    /// <inheritdoc cref="MpvRenderContext.AdvancedControl"/>
    public bool AdvancedControl { get; init; }
}

public readonly record struct MpvSoftwareRenderTarget(
    int Width,
    int Height,
    int Stride,
    MpvSoftwarePixelFormat PixelFormat,
    nint Buffer);
