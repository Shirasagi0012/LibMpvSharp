using Avalonia;
using Avalonia.Media;
using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using SkiaSharp;

namespace LibMpvSharp.Avalonia;

internal sealed class SkiaFrames : CompositionCustomVisualHandler
{
    private sealed record Present(SharedFrame Frame, TaskCompletionSource Done);
    private sealed record Retire(SharedFrame Frame, TaskCompletionSource Done);
    private readonly Dictionary<SharedFrame, Texture> _textures = new();
    private readonly Action<Exception> _failed;
    private Present? _pending;
    private Texture? _current;
    private bool _stopped;
    public CompositionCustomVisual Visual { get; }

    public SkiaFrames(Compositor compositor, Action<Exception> failed)
    {
        _failed = failed;
        Visual = compositor.CreateCustomVisual(this);
    }

    public Task PresentAsync(SharedFrame frame)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Visual.SendHandlerMessage(new Present(frame, done));
        return done.Task;
    }

    public Task RetireAsync(SharedFrame frame)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Visual.SendHandlerMessage(new Retire(frame, done));
        return done.Task;
    }

    public void Stop() => Visual.SendHandlerMessage(this);

    public override void OnMessage(object message)
    {
        switch (message)
        {
            case Present present when !_stopped:
                _pending = present;
                Invalidate();
                break;
            case Present present:
                present.Done.TrySetResult();
                break;
            case Retire retire:
                try
                {
                    if (_textures.Remove(retire.Frame, out var texture))
                    {
                        if (_current == texture) _current = null;
                        texture.Dispose();
                    }
                    retire.Done.SetResult();
                }
                catch (Exception e) { retire.Done.SetException(e); }
                break;
            default:
                _stopped = true;
                _pending?.Done.TrySetResult();
                _pending = null;
                break;
        }
    }

    public override void OnRender(ImmediateDrawingContext context)
    {
        if (_stopped) return;
        var pending = _pending;
        _pending = null;
        try
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease()
                ?? throw new PlatformNotSupportedException("The compositor has no Skia API lease.");
            if (pending != null)
            {
                var gr = lease.GrContext ?? throw new PlatformNotSupportedException("Skia is using a raster canvas.");
                using (var api = lease.TryLeasePlatformGraphicsApi()
                    ?? throw new PlatformNotSupportedException("Skia cannot lease the platform graphics API."))
                {
                    var gl = api.Context as IGlContext
                        ?? throw new PlatformNotSupportedException("Skia external textures require an OpenGL compositor.");
                    _current?.Release();
                    _current = null;
                    if (!_textures.TryGetValue(pending.Frame, out var texture))
                    {
                        texture = new Texture(gl, gr, pending.Frame);
                        _textures.Add(pending.Frame, texture);
                    }
                    texture.Acquire();
                    _current = texture;
                }
            }
            if (_current != null)
            {
                var size = EffectiveSize;
                lease.SkCanvas.DrawImage(_current.Image, new SKRect(0, 0, (float)size.X, (float)size.Y));
            }
            pending?.Done.TrySetResult();
        }
        catch (Exception e)
        {
            if (pending != null) pending.Done.TrySetException(e);
            else _failed(e);
        }
    }

    // The current slot remains consumer-owned across unrelated redraws. A second slot lets
    // the producer render the replacement before the compositor releases the previous one.
    private sealed class Texture : IDisposable
    {
        private readonly IGlContext _gl;
        private readonly GRContext _gr;
        private readonly IGlExternalImageTexture _external;
        private readonly bool _keyed;
        private bool _acquired;
        public SKImage Image { get; }

        public Texture(IGlContext gl, GRContext gr, SharedFrame frame)
        {
            _gl = gl;
            _gr = gr;
            _keyed = frame.Keyed;
            var feature = gl.TryGetFeature<IGlContextExternalObjectsFeature>();
            if (feature == null || !feature.SupportedImportableExternalImageTypes.Contains(frame.Handle.HandleDescriptor))
                throw new PlatformNotSupportedException("The Skia GL context cannot import the producer texture.");
            var props = frame.Properties;
            _external = feature.ImportImage(frame.Handle, props);
            try
            {
                using var backend = new GRBackendTexture(props.Width, props.Height, false,
                    new GRGlTextureInfo((uint)_external.TextureType, (uint)_external.TextureId, (uint)_external.InternalFormat));
                Image = SKImage.FromTexture(gr, backend,
                    props.TopLeftOrigin ? GRSurfaceOrigin.TopLeft : GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888)
                    ?? throw new InvalidOperationException("Skia could not wrap the imported GL texture.");
            }
            catch { _external.Dispose(); throw; }
        }

        public void Acquire()
        {
            if (_keyed) _external.AcquireKeyedMutex(1);
            _acquired = true;
        }

        public void Release()
        {
            if (!_acquired) return;
            _gr.Flush();
            _gr.Submit();
            if (_keyed) _external.ReleaseKeyedMutex(0);
            else _gl.GlInterface.Finish();
            _acquired = false;
        }

        public void Dispose()
        {
            using (_gl.EnsureCurrent())
            {
                Release();
                Image.Dispose();
                _external.Dispose();
            }
        }
    }
}
