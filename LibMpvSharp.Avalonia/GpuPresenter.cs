using System.Collections.Concurrent;
using System.Numerics;
using Avalonia;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace LibMpvSharp.Avalonia;

internal sealed class GpuPresenter(MpvVideoView view, MpvClient client, bool skia) : Presenter(view, client)
{
    private const int SlotCount = 3;

    private readonly AutoResetEvent _wake = new(false);
    private readonly CancellationTokenSource _stopCts = new();
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly BlockingCollection<FrameSlot> _freeSlots = new();
    private readonly Lock _sizeLock = new();
    private PixelSize _size;
    private volatile bool _stopping;
    private int _force;
    private Compositor? _compositor;
    private CompositionDrawingSurface? _surface;
    private CompositionVisual? _visual;
    private SkiaFrames? _skia;
    private MpvRenderContext? _renderContext;
    private Task? _worker;

    private readonly Lock _surfaceLock = new();
    private FrameSlot? _readySurfaceSlot;
    private bool _surfaceUpdateScheduled;
    private PixelSize _surfaceFrameSize;

    public override async Task StartAsync(CancellationToken cancellation)
    {
        var compositor = View.Compositor;
        _compositor = compositor;
        var interop = await compositor.TryGetCompositionGpuInterop()
            ?? throw new PlatformNotSupportedException("Avalonia GPU image interop is unavailable.");
        cancellation.ThrowIfCancellationRequested();
        if (skia)
        {
            _skia = new SkiaFrames(compositor, ReportError, OnFrameSwapped, _freeSlots.Add, View.IsWayland);
            _visual = _skia.Visual;
        }
        else
        {
            _surface = compositor.CreateDrawingSurface();
            var visual = compositor.CreateSurfaceVisual();
            visual.Surface = _surface;
            _visual = visual;
        }
        ElementComposition.SetElementChildVisual(View, _visual);
        Redraw();
        var x11 = View.IsX11;
        var display = View.NativeDisplayProvider;
        _worker = Task.Factory.StartNew(() => Run(interop, x11, display),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        await _initialized.Task.WaitAsync(cancellation);
    }

    public override void Redraw()
    {
        if (_stopping || _visual == null) return;
        if (_skia != null)
            _visual.Size = new Vector2((float)View.Bounds.Width, (float)View.Bounds.Height);
        else
            UpdateSurfaceBounds();

        lock (_sizeLock) _size = View.TargetSize;
        Interlocked.Exchange(ref _force, 1);
        _wake.Set();
    }

    private void UpdateSurfaceBounds()
    {
        if (_surfaceFrameSize == default) return;
        var rect = SharedFrame.Fit(_surfaceFrameSize, View.Bounds.Size);
        _visual!.Size = new Vector2((float)rect.Width, (float)rect.Height);
        _visual.Offset = new Vector3((float)rect.X, (float)rect.Y, 0);
    }

    private void OnFrameSwapped()
    {
        var ctx = Volatile.Read(ref _renderContext);
        if (ctx != null && !ctx.IsDisposed)
        {
            try { ctx.ReportSwap(); }
            catch (ObjectDisposedException) { }
        }
    }

    private void Run(ICompositionGpuInterop interop, bool x11, MpvNativeDisplayProvider? display)
    {
        try
        {
            using var producer = FrameProducer.Create(Client.Player, interop, x11, display, Renderer);
            Volatile.Write(ref _renderContext, producer.Context);
            producer.Context.SetUpdateSignal(_wake);
            RenderFrames(producer, interop);
        }
        catch (OperationCanceledException) when (_stopping) { }
        catch (Exception e)
        {
            if (!_initialized.TrySetException(e) && !_stopping) ReportError(e);
        }
        finally
        {
            Volatile.Write(ref _renderContext, null);
        }
    }

    private void RenderFrames(FrameProducer producer, ICompositionGpuInterop interop)
    {
        var slots = new List<FrameSlot>(SlotCount);
        var waitMs = Timeout.Infinite;
        try
        {
            while (true)
            {
                // mpv can wait for ReportSwap before issuing its next update. Reuse this
                // worker's wait for a single check if Wayland consumed its last callback.
                if (!_wake.WaitOne(waitMs))
                {
                    waitMs = Timeout.Infinite;
                    _skia!.WakeIfPending();
                    continue;
                }
                if (_stopping) break;

                var force = Interlocked.Exchange(ref _force, 0) != 0;
                if (!producer.Context.Update().HasFlag(MpvRenderUpdateFlags.Frame) && !force) continue;

                if (!_freeSlots.TryTake(out var slot) && slots.Count == SlotCount)
                    slot = _freeSlots.Take(_stopCts.Token);

                PixelSize size;
                lock (_sizeLock) size = _size;
                var target = Hdr?.Requested;
                var hdr = target != null;
                float whiteScale = target?.ScRgbScale ?? 1;
                float skiaScale = skia ? whiteScale : 1;
                if (slot == null)
                {
                    slot = new FrameSlot(producer.Allocate(size, hdr));
                    slot.Frame.SkiaWhiteScale = skiaScale;
                    slots.Add(slot);
                }
                PrepareSlot(slot, size, hdr, skiaScale, producer, interop);
                Hdr?.Options.Apply(target);
                slot.Frame.Render(skia ? 1 : whiteScale);
                if (_skia != null)
                    waitMs = _skia.Publish(slot);
                else
                    PublishSurfaceSlot(slot);
                Hdr?.Report(hdr);
                _initialized.TrySetResult();
            }
        }
        finally
        {
            try
            {
                if (_skia != null)
                    Dispatcher.UIThread.InvokeAsync(() => _skia.RetireAsync()).GetAwaiter().GetResult();
                else
                    Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        lock (_surfaceLock) _readySurfaceSlot = null;
                        return Task.WhenAll(slots.Select(s => s.ReleaseImportAsync()));
                    }, DispatcherPriority.Send).GetAwaiter().GetResult();
            }
            finally
            {
                foreach (var slot in slots)
                    slot.Frame.Dispose();
            }
        }
    }

    private void PrepareSlot(FrameSlot slot, PixelSize size, bool hdr, float skiaScale, FrameProducer producer, ICompositionGpuInterop interop)
    {
        var previous = slot.Frame;
        var replace = previous.Size != size || previous.IsHdr != hdr || previous.SkiaWhiteScale != skiaScale;
        if (!replace && (_skia != null || slot.Imported != null)) return;

        // Only reallocate a free slot. The ready and displayed frames keep their imports.
        if (replace)
        {
            slot.Frame = producer.Allocate(size, hdr);
            slot.Frame.SkiaWhiteScale = skiaScale;
        }
        try
        {
            if (_skia != null)
                Dispatcher.UIThread.InvokeAsync(() => _skia.RetireAsync(previous)).GetAwaiter().GetResult();
            else
                Dispatcher.UIThread.InvokeAsync(() => slot.ImportAsync(interop), DispatcherPriority.Send)
                    .GetAwaiter().GetResult();
        }
        finally
        {
            if (replace) previous.Dispose();
        }
    }

    private void PublishSurfaceSlot(FrameSlot slot)
    {
        lock (_surfaceLock)
        {
            if (_stopping) return;
            if (_readySurfaceSlot != null)
                _freeSlots.Add(_readySurfaceSlot);
            _readySurfaceSlot = slot;
            if (_surfaceUpdateScheduled) return;
            _surfaceUpdateScheduled = true;
        }
        Dispatcher.UIThread.Post(ScheduleSurfaceCompositionUpdate, DispatcherPriority.Send);
    }

    private void ScheduleSurfaceCompositionUpdate()
    {
        if (!_stopping)
            _compositor!.RequestCompositionUpdate(OnSurfaceCompositionUpdate);
    }

    private void OnSurfaceCompositionUpdate()
    {
        FrameSlot? slot;
        lock (_surfaceLock)
        {
            _surfaceUpdateScheduled = false;
            if (_stopping || _readySurfaceSlot == null) return;
            slot = _readySurfaceSlot;
            _readySurfaceSlot = null;
        }

        try
        {
            var size = slot.Frame.Size;
            var update = slot.Frame.Keyed
                ? _surface!.UpdateWithKeyedMutexAsync(slot.Imported!, 1, 0)
                : _surface!.UpdateAsync(slot.Imported!);
            slot.InFlight = ReturnAfterUpdateAsync(slot, update);
            if (_surfaceFrameSize != size)
            {
                _surfaceFrameSize = size;
                UpdateSurfaceBounds();
            }

            // Report submission in this composition batch so mpv can prepare its next frame.
            OnFrameSwapped();
        }
        catch (Exception e) { if (!_stopping) ReportError(e); }
    }

    private async Task ReturnAfterUpdateAsync(FrameSlot slot, Task update)
    {
        try
        {
            await update.ConfigureAwait(false);
            slot.Frame.MutexKey = 0;
            _freeSlots.Add(slot);
        }
        catch (Exception e) { if (!_stopping) ReportError(e); }
    }

    public override async ValueTask DisposeAsync()
    {
        _stopping = true;
        _stopCts.Cancel();
        _skia?.Stop();
        _wake.Set();
        try { if (_worker != null) await _worker; }
        finally
        {
            if (_visual != null) ElementComposition.SetElementChildVisual(View, null);
            _surface?.Dispose();
            _wake.Dispose();
            _stopCts.Dispose();
            _freeSlots.Dispose();
        }
    }
}

internal sealed class FrameSlot(SharedFrame frame)
{
    public SharedFrame Frame { get; set; } = frame;

    // CompositionDrawingSurface imports. Skia owns its texture cache on the render thread.
    public ICompositionImportedGpuImage? Imported { get; private set; }
    public Task InFlight { get; set; } = Task.CompletedTask;

    public async Task ImportAsync(ICompositionGpuInterop interop)
    {
        var release = Imported?.DisposeAsync() ?? default;
        Imported = null;
        try
        {
            Imported = interop.ImportImage(Frame.Handle, Frame.Properties);
            await Imported.ImportCompleted;
        }
        finally { await release; }
    }

    public async Task ReleaseImportAsync()
    {
        try { await InFlight; }
        finally
        {
            if (Imported != null) await Imported.DisposeAsync();
        }
    }
}
