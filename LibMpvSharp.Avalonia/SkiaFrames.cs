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
internal sealed class SkiaFrames : CompositionCustomVisualHandler, IDisposable
{
    private const int IdleGraceTicks = 30;
    private static readonly object WakeMessage = new();
    private sealed record RetireAll(TaskCompletionSource Done);

    private readonly Dictionary<SharedFrame, Texture> _textures = new();
    private readonly Action<Exception> _failed;
    private readonly Action _onSwapped;
    private readonly Lock _mailboxLock = new();
    private readonly Queue<SharedFrame> _freeSlots = new();
    private readonly SemaphoreSlim _freeSignal = new(0);

    private SharedFrame? _ready;
    private Texture? _current;
    private bool _stopped;
    private bool _clockActive;
    private bool _wakeScheduled;
    private int _idleTicks;

    public CompositionCustomVisual Visual { get; }

    public SkiaFrames(Compositor compositor, Action<Exception> failed, Action onSwapped)
    {
        _failed = failed;
        _onSwapped = onSwapped;
        Visual = compositor.CreateCustomVisual(this);
    }

    public void RegisterSlots(SharedFrame[] frames)
    {
        lock (_mailboxLock)
        {
            _freeSlots.Clear();
            while (_freeSignal.CurrentCount > 0)
                _freeSignal.Wait(0);
            foreach (var f in frames)
            {
                _freeSlots.Enqueue(f);
                _freeSignal.Release();
            }
        }
    }

    public SharedFrame? AcquireFreeSlot(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            lock (_mailboxLock)
            {
                if (_freeSlots.Count > 0)
                    return _freeSlots.Dequeue();
                if (_ready != null)
                {
                    var stale = _ready;
                    _ready = null;
                    return stale;
                }
            }
            try { _freeSignal.Wait(5, stoppingToken); }
            catch (OperationCanceledException) { return null; }
        }
        return null;
    }

    public void Publish(SharedFrame frame)
    {
        bool needWake;
        lock (_mailboxLock)
        {
            if (_stopped)
            {
                _freeSlots.Enqueue(frame);
                _freeSignal.Release();
                return;
            }

            if (_ready != null)
            {
                // Recycle the unconsumed frame directly back to the producer (its MutexKey stays 1).
                _freeSlots.Enqueue(_ready);
                _freeSignal.Release();
            }
            _ready = frame;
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

    public Task RetireAllAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Visual.SendHandlerMessage(new RetireAll(done));
        return done.Task;
    }

    public void Stop()
    {
        lock (_mailboxLock)
        {
            _stopped = true;
            _ready = null;
            _freeSignal.Release();
        }
        Visual.SendHandlerMessage(this);
    }

    public void Dispose() => _freeSignal.Dispose();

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

            case RetireAll retire:
                try
                {
                    lock (_mailboxLock)
                    {
                        _ready = null;
                        _freeSlots.Clear();
                    }
                    _current = null;
                    foreach (var texture in _textures.Values)
                        texture.Dispose();
                    _textures.Clear();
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

        SharedFrame? nextFrame;
        lock (_mailboxLock)
        {
            nextFrame = _ready;
            _ready = null;
        }

        try
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease()
                ?? throw new PlatformNotSupportedException("The compositor has no Skia API lease.");
            if (nextFrame != null)
            {
                var gr = lease.GrContext ?? throw new PlatformNotSupportedException("Skia is using a raster canvas.");
                using (var api = lease.TryLeasePlatformGraphicsApi()
                    ?? throw new PlatformNotSupportedException("Skia cannot lease the platform graphics API."))
                {
                    var gl = api.Context as IGlContext
                        ?? throw new PlatformNotSupportedException("Skia external textures require an OpenGL compositor.");

                    SharedFrame? retired = null;
                    if (_current != null)
                    {
                        _current.Release();
                        retired = _current.Frame;
                        _current = null;
                    }

                    if (!_textures.TryGetValue(nextFrame, out var texture))
                    {
                        texture = new Texture(gl, gr, nextFrame);
                        _textures.Add(nextFrame, texture);
                    }

                    texture.Acquire();
                    _current = texture;

                    if (retired != null)
                    {
                        lock (_mailboxLock)
                        {
                            if (!_stopped)
                            {
                                _freeSlots.Enqueue(retired);
                                _freeSignal.Release();
                            }
                        }
                    }
                }
            }
            if (_current != null)
            {
                var size = EffectiveSize;
                lease.SkCanvas.DrawImage(_current.Image, new SKRect(0, 0, (float)size.X, (float)size.Y));
            }

            if (nextFrame != null)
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
        public SharedFrame Frame { get; }
        public SKImage Image { get; }

        public Texture(IGlContext gl, GRContext gr, SharedFrame frame)
        {
            Frame = frame;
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
