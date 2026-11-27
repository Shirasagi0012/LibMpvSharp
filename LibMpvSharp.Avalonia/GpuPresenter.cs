using System.Numerics;
using Avalonia;
using Avalonia.Rendering;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;

namespace LibMpvSharp.Avalonia;

internal sealed class GpuPresenter(MpvVideoView view, MpvClient client, bool skia) : Presenter(view, client)
{
    private readonly AutoResetEvent _wake = new(false);
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _sizeLock = new();
    private PixelSize _size;
    private volatile bool _stopping;
    private int _force;
    private CompositionDrawingSurface? _surface;
    private CompositionVisual? _visual;
    private SkiaFrames? _skia;
    private Task? _worker;

    public override async Task StartAsync(CancellationToken cancellation)
    {
        var compositor = View.Compositor;
        var interop = await compositor.TryGetCompositionGpuInterop()
            ?? throw new PlatformNotSupportedException("Avalonia GPU image interop is unavailable.");
        cancellation.ThrowIfCancellationRequested();
        if (skia)
        {
            _skia = new SkiaFrames(compositor, ReportError);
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

    private void Run(ICompositionGpuInterop interop, bool x11, MpvNativeDisplayProvider? display)
    {
        try
        {
            using var producer = FrameProducer.Create(Client, interop, x11, display);
            producer.Context.SetUpdateCallback(() => _wake.Set());
            Slot?[] slots = new Slot?[2];
            PixelSize allocated = default;
            var next = 0;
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

                    if (allocated != size)
                    {
                        ReleaseSlots(slots);
                        for (int i = 0; i < slots.Length; i++)
                            slots[i] = new Slot(this, producer.Allocate(size), interop);
                        allocated = size;
                    }
                    var slot = slots[next]!;
                    slot.Frame.Render();
                    Dispatcher.UIThread.InvokeAsync(slot.PresentAsync).GetAwaiter().GetResult();
                    _initialized.TrySetResult();
                    next ^= 1;
                }
            }
            finally { ReleaseSlots(slots); }
        }
        catch (Exception e)
        {
            if (!_initialized.TrySetException(e) && !_stopping) ReportError(e);
        }
    }

    private static void ReleaseSlots(Slot?[] slots)
    {
        var first = slots[0];
        var second = slots[1];
        Array.Clear(slots);
        try { first?.Dispose(); }
        finally { second?.Dispose(); }
    }

    public override async ValueTask DisposeAsync()
    {
        _stopping = true;
        _skia?.Stop();
        _wake.Set();
        try { if (_worker != null) await _worker; }
        finally
        {
            if (_visual != null) ElementComposition.SetElementChildVisual(View, null);
            _surface?.Dispose();
            _wake.Dispose();
        }
    }

    private sealed class Slot(GpuPresenter presenter, SharedFrame frame, ICompositionGpuInterop interop)
    {
        private ICompositionImportedGpuImage? _imported;
        public SharedFrame Frame => frame;

        public async Task PresentAsync()
        {
            if (presenter._stopping) return;
            if (presenter._skia != null)
                await presenter._skia.PresentAsync(frame);
            else
            {
                if (_imported == null)
                {
                    _imported = interop.ImportImage(frame.Handle, frame.Properties);
                    await _imported.ImportCompleted;
                }
                if (frame.Keyed)
                    await presenter._surface!.UpdateWithKeyedMutexAsync(_imported, 1, 0);
                else
                    await presenter._surface!.UpdateAsync(_imported);
            }
        }

        public void Dispose()
        {
            try
            {
                Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    if (_imported != null) await _imported.DisposeAsync();
                    if (presenter._skia != null) await presenter._skia.RetireAsync(frame);
                }).GetAwaiter().GetResult();
            }
            finally { frame.Dispose(); }
        }
    }
}
