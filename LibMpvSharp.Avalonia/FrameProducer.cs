using Avalonia;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using static Avalonia.Platform.KnownPlatformGraphicsExternalImageHandleTypes;
using static Avalonia.Rendering.Composition.CompositionGpuImportedImageSynchronizationCapabilities;

namespace LibMpvSharp.Avalonia;

// All producer calls, including disposal, execute on the same worker and native graphics context.
internal abstract class FrameProducer : IDisposable
{
    public abstract MpvRenderContext Context { get; }
    public abstract SharedFrame Allocate(PixelSize size, bool hdr);
    public abstract void Dispose();

    public static FrameProducer Create(MpvClient client, ICompositionGpuInterop interop,
        bool x11, MpvNativeDisplayProvider? display, MpvVideoRenderer renderer)
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (var type in new[] { D3D11TextureNtHandle, D3D11TextureGlobalSharedHandle })
                if (interop.SupportedImageHandleTypes.Contains(type) &&
                    interop.GetSynchronizationCapabilities(type).HasFlag(KeyedMutex))
                    return new D3dProducer(client, interop.DeviceLuid, type, renderer);
            throw new PlatformNotSupportedException("The compositor does not import D3D11 textures with a keyed mutex.");
        }
        if (OperatingSystem.IsLinux() && interop.SupportedImageHandleTypes.Contains(DmaBufFileDescriptor) &&
            interop.GetSynchronizationCapabilities(DmaBufFileDescriptor).HasFlag(Automatic))
            return new EglProducer(client, x11, display, interop.SupportedDmaBufFormats, renderer);
        throw new PlatformNotSupportedException("The compositor has no compatible external image import and synchronization mechanism.");
    }
}

internal abstract class SharedFrame : IDisposable
{
    public abstract PlatformHandle Handle { get; }
    public abstract PlatformGraphicsExternalImageProperties Properties { get; }
    public PixelSize Size => new(Properties.Width, Properties.Height);

    // mpv has already rendered the video and any letterboxing into this frame.
    public static Rect Fit(PixelSize frame, Size viewport)
    {
        var scale = Math.Min(viewport.Width / frame.Width, viewport.Height / frame.Height);
        return new Rect(viewport).CenterRect(new Rect(0, 0, frame.Width * scale, frame.Height * scale));
    }

    public bool IsHdr => Properties.Format == PlatformGraphicsExternalImageFormat.R16G16B16A16Float;
    public bool Keyed => Handle.HandleDescriptor != DmaBufFileDescriptor;
    internal uint MutexKey { get; set; }
    public float SkiaWhiteScale { get; set; } = 1;
    public abstract void Render(float whiteScale);
    public abstract void Dispose();
}
