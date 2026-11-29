using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.OpenGL;
using Avalonia.Platform;
using static Avalonia.OpenGL.GlConsts;

namespace LibMpvSharp.Avalonia;

// The EGL context stays current on GpuPresenter's producer thread until all slots retire.
internal sealed unsafe partial class EglProducer : FrameProducer
{
    private const int EglNone = 0x3038;
    private readonly DisplayConnection _connection;
    private readonly nint _display, _surface, _eglContext;
    private readonly bool _initializedDisplay;
    private readonly GlInterface _gl;
    private readonly MpvOpenGlRenderContext _mpv;
    private GlWhiteScale? _normalize;
    private readonly IReadOnlyList<PlatformGraphicsDrmFormat>? _formats;
    private readonly delegate* unmanaged<nint, nint, int, nint, int*, nint> _createImage;
    private readonly delegate* unmanaged<nint, nint, int> _destroyImage;
    private readonly delegate* unmanaged<nint, nint, int*, int*, ulong*, int> _query;
    private readonly delegate* unmanaged<nint, nint, int*, int*, int*, int> _export;
    public override MpvRenderContext Context => _mpv;

    public EglProducer(MpvPlayer player, bool x11, MpvNativeDisplayProvider? provider,
        IReadOnlyList<PlatformGraphicsDrmFormat>? formats, MpvVideoRenderer renderer)
    {
        _formats = formats;
        _connection = DisplayConnection.Open(x11, provider);
        try
        {
            _display = eglGetPlatformDisplay(x11 ? 0x31D5 : 0x31D8, _connection.Handle, null);
            Require(_display != 0, "get the platform display");
            // A borrowed connection may already be Avalonia's active EGLDisplay.
            // eglInitialize/eglTerminate are not reference-counted.
            if (eglQueryString(_display, 0x3054 /* EGL_VERSION */) == 0)
            {
                Require(eglInitialize(_display, out _, out _) != 0, "initialize the platform display");
                _initializedDisplay = true;
            }
            var extensions = Marshal.PtrToStringAnsi(eglQueryString(_display, 0x3055))?.Split(' ') ?? [];
            if (!extensions.Contains("EGL_MESA_image_dma_buf_export") || !extensions.Contains("EGL_KHR_gl_texture_2D_image"))
                throw new PlatformNotSupportedException("EGL cannot export a GL texture as a DMA-BUF.");
            _createImage = (delegate* unmanaged<nint, nint, int, nint, int*, nint>)Resolve("eglCreateImageKHR");
            _destroyImage = (delegate* unmanaged<nint, nint, int>)Resolve("eglDestroyImageKHR");
            _query = (delegate* unmanaged<nint, nint, int*, int*, ulong*, int>)Resolve("eglExportDMABUFImageQueryMESA");
            _export = (delegate* unmanaged<nint, nint, int*, int*, int*, int>)Resolve("eglExportDMABUFImageMESA");
            Require(eglBindAPI(0x30A0) != 0, "bind OpenGL ES");
            // EGL_SURFACE_TYPE=PBUFFER_BIT, EGL_RENDERABLE_TYPE=OPENGL_ES3_BIT
            int* configAttrs = stackalloc int[] { 0x3033, 1, 0x3040, 0x40, EglNone };
            Require(eglChooseConfig(_display, configAttrs, out var config, 1, out var count) != 0 && count == 1,
                "choose an OpenGL ES 3 pbuffer config");
            int* surfaceAttrs = stackalloc int[] { 0x3057, 1, 0x3056, 1, EglNone };
            _surface = eglCreatePbufferSurface(_display, config, surfaceAttrs);
            Require(_surface != 0, "create a pbuffer");
            int* contextAttrs = stackalloc int[] { 0x3098, 3, EglNone };
            _eglContext = eglCreateContext(_display, config, 0, contextAttrs);
            Require(_eglContext != 0 && eglMakeCurrent(_display, _surface, _surface, _eglContext) != 0, "activate the producer context");
            _gl = new GlInterface(new(GlProfileType.OpenGLES, 3, 0), eglGetProcAddress);
            _mpv = player.CreateOpenGlRenderContext(_connection.Options(eglGetProcAddress, renderer));
        }
        catch { Dispose(); throw; }
    }

    private static nint Resolve(string name)
    {
        var address = eglGetProcAddress(name);
        if (address == 0) throw new PlatformNotSupportedException($"EGL is missing {name}.");
        return address;
    }

    private static void Require(bool success, string operation)
    {
        if (!success) throw new InvalidOperationException($"Could not {operation} (EGL error 0x{eglGetError():X}).");
    }

    public override SharedFrame Allocate(PixelSize size, bool hdr) => new Image(this, size, hdr);

    public override void Dispose()
    {
        _normalize?.Dispose();
        _mpv?.Dispose();
        if (_display != 0)
        {
            eglMakeCurrent(_display, 0, 0, 0);
            if (_eglContext != 0) eglDestroyContext(_display, _eglContext);
            if (_surface != 0) eglDestroySurface(_display, _surface);
            if (_initializedDisplay) eglTerminate(_display);
        }
        _connection.Dispose();
    }

    private sealed class Image : SharedFrame
    {
        private readonly EglProducer _owner;
        private readonly int _texture, _fbo;
        private readonly nint _image;
        private int[] _fds = [];
        public override PlatformHandle Handle { get; }
        public override PlatformGraphicsExternalImageProperties Properties { get; }

        public Image(EglProducer owner, PixelSize size, bool hdr)
        {
            _owner = owner;
            var gl = owner._gl;
            try
            {
                _texture = gl.GenTexture();
                gl.BindTexture(GL_TEXTURE_2D, _texture);
                gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
                gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
                gl.TexImage2D(GL_TEXTURE_2D, 0, hdr ? GL_RGBA16F : GL_RGBA8, size.Width, size.Height,
                    0, GL_RGBA, hdr ? GL_HALF_FLOAT : GL_UNSIGNED_BYTE, 0);
                _fbo = gl.GenFramebuffer();
                gl.BindFramebuffer(GL_FRAMEBUFFER, _fbo);
                gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, _texture, 0);
                if (gl.CheckFramebufferStatus(GL_FRAMEBUFFER) != GL_FRAMEBUFFER_COMPLETE)
                    throw new InvalidOperationException("The DMA-BUF producer framebuffer is incomplete.");

                _image = owner._createImage(owner._display, owner._eglContext, 0x30B1, _texture, null);
                Require(_image != 0, "create an EGL image from the render texture");
                int fourcc, planes;
                Require(owner._query(owner._display, _image, &fourcc, &planes, null) != 0, "query the DMA-BUF format");
                if (planes is < 1 or > 4) throw new NotSupportedException($"Unsupported DMA-BUF plane count {planes}.");
                ulong* modifiers = stackalloc ulong[planes];
                Require(owner._query(owner._display, _image, null, null, modifiers) != 0, "query the DMA-BUF modifier");
                var drm = new PlatformGraphicsDrmFormat((uint)fourcc, modifiers[0]);
                if (owner._formats != null && !owner._formats.Contains(drm))
                    throw new NotSupportedException($"The compositor cannot import DRM format 0x{fourcc:X} modifier 0x{drm.Modifier:X}.");

                var format = fourcc switch
                {
                    0x48344241 when hdr => PlatformGraphicsExternalImageFormat.R16G16B16A16Float, // AB4H
                    0x34324241 or 0x34324258 when !hdr => PlatformGraphicsExternalImageFormat.R8G8B8A8UNorm, // AB24/XB24
                    0x34325241 or 0x34325258 when !hdr => PlatformGraphicsExternalImageFormat.B8G8R8A8UNorm, // AR24/XR24
                    _ => throw new NotSupportedException($"Unsupported DMA-BUF DRM format 0x{fourcc:X}.")
                };
                _fds = new int[planes];
                Array.Fill(_fds, -1);
                var strides = new uint[planes];
                var offsets = new uint[planes];
                fixed (int* fds = _fds)
                fixed (uint* pitches = strides, starts = offsets)
                    Require(owner._export(owner._display, _image, fds, (int*)pitches, (int*)starts) != 0, "export DMA-BUF planes");
                // Mesa may export one fd for several planes and put -1 in subsequent slots.
                // Avalonia expects an actual fd for every plane. Only close the exported fds.
                int[]? planeFds = _fds;
                if (_fds.Skip(1).All(fd => fd < 0)) planeFds = null;
                else if (_fds.Any(fd => fd < 0))
                    throw new NotSupportedException("Ambiguous DMA-BUF plane file descriptors.");
                Handle = new PlatformHandle(_fds[0], KnownPlatformGraphicsExternalImageHandleTypes.DmaBufFileDescriptor);
                Properties = new()
                {
                    Width = size.Width, Height = size.Height, Format = format, TopLeftOrigin = true,
                    ColorSpace = hdr ? PlatformColorSpace.ScRgbLinear : PlatformColorSpace.Unmanaged,
                    DmaBufProperties = new()
                    {
                        DrmFormat = drm.Format, DrmModifier = drm.Modifier, PlaneCount = planes,
                        PlaneFds = planeFds, PlaneStrides = strides, PlaneOffsets = offsets
                    }
                };
            }
            catch { Dispose(); throw; }
        }

        public override void Render(float whiteScale)
        {
            _owner._mpv.Render(new(_fbo, Properties.Width, Properties.Height, IsHdr ? GL_RGBA16F : GL_RGBA8),
                new() { DisableTargetTimeBlocking = true });
            if (whiteScale != 1)
                (_owner._normalize ??= new(_owner._gl)).Apply(_fbo, Size, whiteScale);
            _owner._gl.Finish();
        }

        public override void Dispose()
        {
            foreach (var fd in _fds)
                if (fd >= 0) close(fd);
            if (_image != 0) _owner._destroyImage(_owner._display, _image);
            if (_fbo != 0) _owner._gl.DeleteFramebuffer(_fbo);
            if (_texture != 0) _owner._gl.DeleteTexture(_texture);
        }
    }

    private const string Egl = "libEGL.so.1";
    [LibraryImport(Egl)] private static partial nint eglGetPlatformDisplay(int platform, nint native, nint* attributes);
    [LibraryImport(Egl)] private static partial int eglInitialize(nint d, out int major, out int minor);
    [LibraryImport(Egl)] private static partial nint eglQueryString(nint d, int name);
    [LibraryImport(Egl, StringMarshalling = StringMarshalling.Utf8)] private static partial nint eglGetProcAddress(string name);
    [LibraryImport(Egl)] private static partial int eglBindAPI(int api);
    [LibraryImport(Egl)] private static partial int eglChooseConfig(nint d, int* attrs, out nint config, int size, out int count);
    [LibraryImport(Egl)] private static partial nint eglCreatePbufferSurface(nint d, nint config, int* attrs);
    [LibraryImport(Egl)] private static partial nint eglCreateContext(nint d, nint config, nint share, int* attrs);
    [LibraryImport(Egl)] private static partial int eglMakeCurrent(nint d, nint draw, nint read, nint ctx);
    [LibraryImport(Egl)] private static partial int eglDestroyContext(nint d, nint ctx);
    [LibraryImport(Egl)] private static partial int eglDestroySurface(nint d, nint surface);
    [LibraryImport(Egl)] private static partial int eglTerminate(nint d);
    [LibraryImport(Egl)] private static partial int eglGetError();
    [LibraryImport("libc")] private static partial int close(int fd);
}
