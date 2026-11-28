using Avalonia;
using Avalonia.Media;
using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace LibMpvSharp.Avalonia;

/// <summary>
/// Zero-copy Skia compositor presenter driven by the render-thread animation clock
/// (<see cref="OnAnimationFrameUpdate"/>), which executes before VisualOwnPropertiesUpdatePass
/// in ServerCompositor.ExecuteGlobalPasses — eliminating the +1 VSync delay of SendHandlerMessage
/// and eliminating per-frame UI-thread round-trips and CompositionBatch contention.
/// </summary>
internal sealed class SkiaFrames : CompositionCustomVisualHandler
{
    private const int IdleGraceTicks = 30;
    private static readonly object WakeMessage = new();
    private sealed record Retire(SharedFrame? Frame, TaskCompletionSource Done);

    private readonly Dictionary<SharedFrame, Texture> _textures = new();
    private readonly Action<Exception> _failed;
    private readonly Action _onSwapped;
    private readonly Lock _mailboxLock = new();
    private readonly Action<FrameSlot> _returnSlot;

    private FrameSlot? _ready;
    private Texture? _current;
    private bool _stopped;
    private bool _clockActive;
    private bool _wakeScheduled;
    private int _idleTicks;

    public CompositionCustomVisual Visual { get; }

    public SkiaFrames(Compositor compositor, Action<Exception> failed, Action onSwapped, Action<FrameSlot> returnSlot)
    {
        _failed = failed;
        _onSwapped = onSwapped;
        _returnSlot = returnSlot;
        Visual = compositor.CreateCustomVisual(this);
    }

    public void Publish(FrameSlot slot)
    {
        bool needWake;
        lock (_mailboxLock)
        {
            if (_stopped) return;
            if (_ready != null)
                _returnSlot(_ready);
            _ready = slot;
            _idleTicks = 0;

            needWake = !_clockActive && !_wakeScheduled;
            if (needWake)
                _wakeScheduled = true;
        }

        if (needWake)
        {
            Dispatcher.UIThread.Post(() =>
            {
                lock (_mailboxLock)
                {
                    if (_stopped) return;
                }
                Visual.SendHandlerMessage(WakeMessage);
            }, DispatcherPriority.Send);
        }
    }

    public Task RetireAsync(SharedFrame? frame = null)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Visual.SendHandlerMessage(new Retire(frame, done));
        return done.Task;
    }

    public void Stop()
    {
        lock (_mailboxLock)
        {
            _stopped = true;
            _ready = null;
        }
        Visual.SendHandlerMessage(this);
    }

    public override void OnMessage(object message)
    {
        switch (message)
        {
            case var msg when ReferenceEquals(msg, WakeMessage):
                lock (_mailboxLock)
                {
                    _wakeScheduled = false;
                    if (_stopped) return;
                    _clockActive = true;
                    _idleTicks = 0;
                }
                Invalidate();
                RegisterForNextAnimationFrameUpdate();
                break;

            case Retire retire:
                try
                {
                    if (retire.Frame != null)
                    {
                        if (_textures.Remove(retire.Frame, out var texture))
                            texture.Dispose();
                    }
                    else
                    {
                        lock (_mailboxLock) _ready = null;
                        _current = null;
                        foreach (var texture in _textures.Values)
                            texture.Dispose();
                        _textures.Clear();
                    }
                    retire.Done.TrySetResult();
                }
                catch (Exception e) { retire.Done.TrySetException(e); }
                break;

            default:
                lock (_mailboxLock)
                {
                    _stopped = true;
                    _clockActive = false;
                    _wakeScheduled = false;
                    _ready = null;
                }
                break;
        }
    }

    public override void OnAnimationFrameUpdate()
    {
        bool hasReady;
        bool keepAlive;
        lock (_mailboxLock)
        {
            if (_stopped)
            {
                _clockActive = false;
                return;
            }
            hasReady = _ready != null;
            if (hasReady)
            {
                _idleTicks = 0;
                keepAlive = true;
            }
            else if (++_idleTicks < IdleGraceTicks)
            {
                keepAlive = true;
            }
            else
            {
                _clockActive = false;
                keepAlive = false;
            }
        }

        if (hasReady)
            Invalidate();
        if (keepAlive)
            RegisterForNextAnimationFrameUpdate();
    }

    public override void OnRender(ImmediateDrawingContext context)
    {
        if (_stopped) return;

        FrameSlot? nextSlot;
        lock (_mailboxLock)
        {
            nextSlot = _ready;
            _ready = null;
        }

        try
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease()
                ?? throw new PlatformNotSupportedException("The compositor has no Skia API lease.");
            if (nextSlot != null)
            {
                var gr = lease.GrContext ?? throw new PlatformNotSupportedException("Skia is using a raster canvas.");
                using (var api = lease.TryLeasePlatformGraphicsApi()
                    ?? throw new PlatformNotSupportedException("Skia cannot lease the platform graphics API."))
                {
                    var gl = api.Context as IGlContext
                        ?? throw new PlatformNotSupportedException("Skia external textures require an OpenGL compositor.");

                    if (!_textures.TryGetValue(nextSlot.Frame, out var texture))
                    {
                        texture = new Texture(gl, gr, nextSlot);
                        _textures.Add(nextSlot.Frame, texture);
                    }

                    texture.Acquire();
                    var previous = _current;
                    _current = texture;
                    if (previous != null)
                    {
                        previous.Release();
                        _returnSlot(previous.Slot);
                    }
                }
            }
            if (_current != null)
            {
                var size = EffectiveSize;
                var rect = SharedFrame.Fit(_current.Frame.Size, new Size(size.X, size.Y));
                lease.SkCanvas.DrawImage(_current.Image,
                    new SKRect((float)rect.X, (float)rect.Y, (float)rect.Right, (float)rect.Bottom));
            }

            if (nextSlot != null)
                _onSwapped();
        }
        catch (Exception e)
        {
            _failed(e);
        }
    }

    // The current slot remains consumer-owned across unrelated redraws. Additional slots let
    // the producer render upcoming frames in parallel without blocking on the compositor VSync.
    private sealed class Texture : IDisposable
    {
        private readonly IGlContext _gl;
        private readonly GRContext _gr;
        private readonly IGlExternalImageTexture _external;
        private readonly bool _keyed;
        private bool _acquired;
        public FrameSlot Slot { get; }
        public SharedFrame Frame { get; }
        public SKImage Image { get; }

        public Texture(IGlContext gl, GRContext gr, FrameSlot slot)
        {
            Slot = slot;
            Frame = slot.Frame;
            _gl = gl;
            _gr = gr;
            _keyed = Frame.Keyed;
            var feature = gl.TryGetFeature<IGlContextExternalObjectsFeature>();
            if (feature == null || !feature.SupportedImportableExternalImageTypes.Contains(Frame.Handle.HandleDescriptor))
                throw new PlatformNotSupportedException("The Skia GL context cannot import the producer texture.");
            var props = Frame.Properties;
            _external = feature.ImportImage(Frame.Handle, props);
            try
            {
                using var backend = new GRBackendTexture(props.Width, props.Height, false,
                    new GRGlTextureInfo((uint)_external.TextureType, (uint)_external.TextureId, (uint)_external.InternalFormat));
                using var colorSpace = Frame.IsHdr ? ScRgbSource(Frame.SkiaWhiteScale) : null;
                Image = SKImage.FromTexture(gr, backend,
                    props.TopLeftOrigin ? GRSurfaceOrigin.TopLeft : GRSurfaceOrigin.BottomLeft,
                    Frame.IsHdr ? SKColorType.RgbaF16 : SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace)
                    ?? throw new InvalidOperationException("Skia could not wrap the imported GL texture.");
            }
            catch { _external.Dispose(); throw; }
        }

        private static SKColorSpace ScRgbSource(float scale)
        {
            // Fold the scRGB-to-UI-white gain into Skia's existing image conversion.
            var xyz = SKColorSpaceXyz.Srgb.Values;
            for (int i = 0; i < xyz.Length; ++i) xyz[i] *= scale;
            return SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Linear, new SKColorSpaceXyz(xyz));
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
            Frame.MutexKey = 0;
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
