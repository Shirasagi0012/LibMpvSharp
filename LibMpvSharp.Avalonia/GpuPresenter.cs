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

    // 3-slot mailbox state for CompositionSurface path (avoids UI batch ping-pong and wasted copies).
    private readonly Lock _surfaceLock = new();
    private readonly Queue<SurfaceSlot> _freeSurfaceSlots = new();
    private readonly SemaphoreSlim _freeSurfaceSignal = new(0);
    private SurfaceSlot? _readySurfaceSlot;
    private bool _surfaceUpdateScheduled;
    private bool _surfaceRetiring;

    internal bool IsSkia => skia;

    public override async Task StartAsync(CancellationToken cancellation)
    {
        var compositor = View.Compositor;
        _compositor = compositor;
        var interop = await compositor.TryGetCompositionGpuInterop()
            ?? throw new PlatformNotSupportedException("Avalonia GPU image interop is unavailable.");
        cancellation.ThrowIfCancellationRequested();
        if (skia)
        {
            _skia = new SkiaFrames(compositor, ReportError, OnFrameSwapped);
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
        _visual.Size = new Vector2((float)View.Bounds.Width, (float)View.Bounds.Height);
        lock (_sizeLock) _size = View.TargetSize;
        Interlocked.Exchange(ref _force, 1);
        _wake.Set();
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
            using var producer = FrameProducer.Create(Client, interop, x11, display);
            Volatile.Write(ref _renderContext, producer.Context);
            producer.Context.SetUpdateCallback(() => _wake.Set());

            if (_skia != null)
                RunSkiaLoop(producer);
            else
                RunSurfaceLoop(producer, interop);
        }
        catch (Exception e)
        {
            if (!_initialized.TrySetException(e) && !_stopping) ReportError(e);
        }
        finally
        {
            Volatile.Write(ref _renderContext, null);
        }
    }

    private void RunSkiaLoop(FrameProducer producer)
    {
        SharedFrame[]? frames = null;
        PixelSize allocated = default;
        try
        {
            while (true)
            {
                _wake.WaitOne();
                if (_stopping) break;

                PixelSize size;
                lock (_sizeLock) size = _size;
                var force = Interlocked.Exchange(ref _force, 0) != 0;
                if (!producer.Context.Update().HasFlag(MpvRenderUpdateFlags.Frame) && !force) continue;

                if (allocated != size || frames == null)
                {
                    ReleaseSkiaFrames(frames);
                    frames = new SharedFrame[SlotCount];
                    for (int i = 0; i < frames.Length; i++)
                        frames[i] = producer.Allocate(size);
                    _skia!.RegisterSlots(frames);
                    allocated = size;
                }

                var frame = _skia!.AcquireFreeSlot(_stopCts.Token);
                if (frame == null || _stopping) break;

                frame.Render();
                _skia.Publish(frame);
                _initialized.TrySetResult();
            }
        }
        finally
        {
            ReleaseSkiaFrames(frames);
        }
    }

    private void ReleaseSkiaFrames(SharedFrame[]? frames)
    {
        if (frames == null) return;
        try
        {
            Dispatcher.UIThread.InvokeAsync(() => _skia!.RetireAllAsync()).GetAwaiter().GetResult();
        }
        finally
        {
            foreach (var frame in frames)
                frame?.Dispose();
        }
    }

    private void RunSurfaceLoop(FrameProducer producer, ICompositionGpuInterop interop)
    {
        SurfaceSlot[]? slots = null;
        PixelSize allocated = default;
        try
        {
            while (true)
            {
                _wake.WaitOne();
                if (_stopping) break;

                PixelSize size;
                lock (_sizeLock) size = _size;
                var force = Interlocked.Exchange(ref _force, 0) != 0;
                if (!producer.Context.Update().HasFlag(MpvRenderUpdateFlags.Frame) && !force) continue;

                if (allocated != size || slots == null)
                {
                    ReleaseSurfaceSlots(slots);
                    slots = new SurfaceSlot[SlotCount];
                    for (int i = 0; i < slots.Length; i++)
                        slots[i] = new SurfaceSlot(producer.Allocate(size), interop);
                    ImportSurfaceSlots(slots);
                    RegisterSurfaceSlots(slots);
                    allocated = size;
                }

                var slot = AcquireFreeSurfaceSlot(_stopCts.Token);
                if (slot == null || _stopping) break;

                slot.Frame.Render();
                PublishSurfaceSlot(slot);
                _initialized.TrySetResult();
            }
        }
        finally
        {
            ReleaseSurfaceSlots(slots);
        }
    }

    private void RegisterSurfaceSlots(SurfaceSlot[] slots)
    {
        lock (_surfaceLock)
        {
            _surfaceRetiring = false;
            _readySurfaceSlot = null;
            _freeSurfaceSlots.Clear();
            while (_freeSurfaceSignal.CurrentCount > 0)
                _freeSurfaceSignal.Wait(0);
            foreach (var s in slots)
            {
                _freeSurfaceSlots.Enqueue(s);
                _freeSurfaceSignal.Release();
            }
        }
    }

    private SurfaceSlot? AcquireFreeSurfaceSlot(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            lock (_surfaceLock)
            {
                if (_freeSurfaceSlots.Count > 0)
                    return _freeSurfaceSlots.Dequeue();
                if (_readySurfaceSlot != null)
                {
                    // Reclaim unconsumed mailbox frame (its MutexKey stays 1) so producer never stalls.
                    var stale = _readySurfaceSlot;
                    _readySurfaceSlot = null;
                    return stale;
                }
            }
            try { _freeSurfaceSignal.Wait(5, token); }
            catch (OperationCanceledException) { return null; }
        }
        return null;
    }

    private void PublishSurfaceSlot(SurfaceSlot slot)
    {
        bool needSchedule;
        lock (_surfaceLock)
        {
            if (_stopping || _surfaceRetiring)
            {
                _freeSurfaceSlots.Enqueue(slot);
                _freeSurfaceSignal.Release();
                return;
            }
            if (_readySurfaceSlot != null)
            {
                _freeSurfaceSlots.Enqueue(_readySurfaceSlot);
                _freeSurfaceSignal.Release();
            }
            _readySurfaceSlot = slot;
            needSchedule = !_surfaceUpdateScheduled;
            if (needSchedule)
                _surfaceUpdateScheduled = true;
        }

        if (needSchedule)
            Dispatcher.UIThread.Post(ScheduleSurfaceCompositionUpdate, DispatcherPriority.Send);
    }

    private void ScheduleSurfaceCompositionUpdate()
    {
        if (_stopping || _compositor == null)
        {
            lock (_surfaceLock) _surfaceUpdateScheduled = false;
            return;
        }
        _compositor.RequestCompositionUpdate(OnSurfaceCompositionUpdate);
    }

    private void OnSurfaceCompositionUpdate()
    {
        SurfaceSlot? slot;
        lock (_surfaceLock)
        {
            _surfaceUpdateScheduled = false;
            if (_stopping || _surfaceRetiring || _readySurfaceSlot == null)
                return;
            slot = _readySurfaceSlot;
            _readySurfaceSlot = null;
        }

        if (slot.Imported == null || _surface == null)
        {
            ReturnSurfaceSlot(slot);
            return;
        }

        Task updateTask;
        try
        {
            updateTask = slot.Frame.Keyed
                ? _surface.UpdateWithKeyedMutexAsync(slot.Imported, 1, 0)
                : _surface.UpdateAsync(slot.Imported);
        }
        catch (Exception ex)
        {
            ReturnSurfaceSlot(slot);
            if (!_stopping) ReportError(ex);
            return;
        }

        // Report swap upon commit submission so mpv prepares the next frame during this
        // VSync interval and coalesces it into the very next CompositionBatch alongside UI updates.
        OnFrameSwapped();

        slot.InFlight = updateTask.ContinueWith(t =>
        {
            if (!t.IsFaulted)
                slot.Frame.MutexKey = 0;
            else if (!_stopping)
                ReportError(t.Exception!.InnerExceptions.Count == 1 ? t.Exception.InnerExceptions[0] : t.Exception);
            ReturnSurfaceSlot(slot);
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void ReturnSurfaceSlot(SurfaceSlot slot)
    {
        lock (_surfaceLock)
        {
            if (!_stopping && !_surfaceRetiring)
            {
                _freeSurfaceSlots.Enqueue(slot);
                _freeSurfaceSignal.Release();
            }
        }
    }

    private static void ImportSurfaceSlots(SurfaceSlot[] slots)
    {
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            foreach (var slot in slots)
                await slot.EnsureImportedAsync();
        }, DispatcherPriority.Send).GetAwaiter().GetResult();
    }

    private void ReleaseSurfaceSlots(SurfaceSlot[]? slots)
    {
        if (slots == null) return;
        lock (_surfaceLock)
        {
            _surfaceRetiring = true;
            _readySurfaceSlot = null;
            _freeSurfaceSlots.Clear();
            _freeSurfaceSignal.Release();
        }
        try
        {
            Dispatcher.UIThread.InvokeAsync(async () =>
            {
                foreach (var slot in slots)
                {
                    try { await slot.InFlight; }
                    catch { }
                    if (slot.Imported != null)
                        await slot.Imported.DisposeAsync();
                }
            }, DispatcherPriority.Send).GetAwaiter().GetResult();
        }
        finally
        {
            foreach (var slot in slots)
                slot.Frame.Dispose();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        _stopping = true;
        _stopCts.Cancel();
        _skia?.Stop();
        _freeSurfaceSignal.Release();
        _wake.Set();
        try { if (_worker != null) await _worker; }
        finally
        {
            if (_visual != null) ElementComposition.SetElementChildVisual(View, null);
            _surface?.Dispose();
            _skia?.Dispose();
            _wake.Dispose();
            _stopCts.Dispose();
            _freeSurfaceSignal.Dispose();
        }
    }

    private sealed class SurfaceSlot(SharedFrame frame, ICompositionGpuInterop interop)
    {
        public SharedFrame Frame => frame;
        public ICompositionImportedGpuImage? Imported { get; private set; }
        public Task InFlight { get; set; } = Task.CompletedTask;

        public async Task EnsureImportedAsync()
        {
            if (Imported != null) return;
            Imported = interop.ImportImage(frame.Handle, frame.Properties);
            await Imported.ImportCompleted;
        }
    }
}
