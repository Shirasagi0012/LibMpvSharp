using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using D9 = Vortice.Direct3D9;

namespace LibMpvSharp.Wpf;

internal sealed partial class D3DImagePresenter(MpvVideoView view, MpvPlayer player) : IVideoPresenter
{
    private readonly Image _visual = new() { Stretch = Stretch.Fill };
    private readonly D3DImage _image = new();
    private nint _hwnd;
    private D9.IDirect3DDevice9Ex? _device9;
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _immediate;
    private ID3D11Query? _completion;
    private MpvD3d11RenderContext? _context;
    private SharedSurface? _back, _front;
    private (int Width, int Height) _size;
    private Task? _worker;
    private bool _pending, _checkDevice;
    private volatile bool _stopped;

    public FrameworkElement Visual => _visual;
    internal bool HasPresented { get; private set; }

    public void Attach()
    {
        _hwnd = ((HwndSource)PresentationSource.FromVisual(view)).Handle;
        nint monitor = MonitorFromWindow(_hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        using var d3d9 = D9.D3D9.Direct3DCreate9Ex();
        uint index = 0;
        for (uint i = 0; i < d3d9.AdapterCount; i++)
        {
            if (d3d9.GetAdapterMonitor(i) == monitor)
            {
                index = i;
                break;
            }
        }
        var parameters = new D9.PresentParameters
        {
            Windowed = true, SwapEffect = D9.SwapEffect.Discard, DeviceWindowHandle = _hwnd,
            BackBufferWidth = 1, BackBufferHeight = 1, BackBufferCount = 1,
        };
        _device9 = d3d9.CreateDeviceEx(index, D9.DeviceType.Hardware, _hwnd,
            D9.CreateFlags.HardwareVertexProcessing | D9.CreateFlags.Multithreaded | D9.CreateFlags.FpuPreserve, parameters);

        var luid = d3d9.GetAdapterLuid(index);
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory4>();
        using var adapter = factory.EnumAdapterByLuid<IDXGIAdapter>(new(luid.LowPart, luid.HighPart));
        D3D11.D3D11CreateDevice(adapter, DriverType.Unknown,
            DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport, null!,
            out _device, out _immediate).CheckError();
        using var multithread = _immediate.QueryInterface<ID3D11Multithread>();
        multithread.SetMultithreadProtected(true);
        _completion = _device.CreateQuery(new QueryDescription(QueryType.Event));
        Resize();
        _context = player.CreateD3d11RenderContext(new(_device.NativePointer));
        _visual.Source = _image;
        _image.IsFrontBufferAvailableChanged += FrontBufferChanged;
        var updates = _context.SetUpdateCallback(new RenderDispatcher(view.Dispatcher), () => RequestFrame(checkDevice: false));
        _ = view.ObserveUpdates(this, updates);
    }

    public void Redraw() => RequestFrame(checkDevice: true);

    private void FrontBufferChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (_image.IsFrontBufferAvailable)
            Redraw();
    }

    private void RequestFrame(bool checkDevice)
    {
        if (_stopped || _context is null || !_image.IsFrontBufferAvailable)
            return;

        _checkDevice |= checkDevice;
        if (_worker is not null)
        {
            _pending = true;
            return;
        }

        try
        {
            if (view.PixelSize != _size)
                Resize();
            var back = _back!;
            bool check = _checkDevice;
            _pending = _checkDevice = false;
            _worker = Task.Run(() =>
            {
                try
                {
                    Render(back, check);
                    if (!_stopped)
                        view.Dispatcher.BeginInvoke(DispatcherPriority.Render, () => Present(back));
                }
                catch (Exception error) { view.Dispatcher.BeginInvoke(() => Fail(error)); }
            });
        }
        catch (Exception error) { Fail(error); }
    }

    private void Present(SharedSurface back)
    {
        if (_stopped)
            return;
        try
        {
            if (_image.IsFrontBufferAvailable && view.PixelSize == _size)
            {
                bool locked = _image.TryLock(new Duration(TimeSpan.Zero));
                try
                {
                    if (!locked)
                    {
                        CompositionTarget.Rendering += RetryPresentation;
                        return;
                    }
                    _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, back.Surface.NativePointer);
                    _image.AddDirtyRect(new Int32Rect(0, 0, _size.Width, _size.Height));
                }
                // WPF increments the lock count even when TryLock times out.
                finally { _image.Unlock(); }
                (_front, _back) = (_back, _front);
                _context!.ReportSwap();
                HasPresented = true;
            }
            _worker = null;
            if (_pending)
                RequestFrame(checkDevice: false);
        }
        catch (Exception error) { Fail(error); }
    }

    private void RetryPresentation(object? sender, EventArgs args)
    {
        CompositionTarget.Rendering -= RetryPresentation;
        if (!_stopped)
            Present(_back!);
    }

    private void Fail(Exception error)
    {
        if (_stopped)
            return;
        _stopped = true;
        view.PresenterFailed(this, error, IsDeviceLost());
    }

    private bool IsDeviceLost()
    {
        if (_device!.DeviceRemovedReason.Failure)
            return true;
        try { _device9!.CheckDeviceState(_hwnd); }
        catch (SharpGenException) { return true; }
        return false;
    }

    // This worker never enters the WPF Dispatcher or touches the displayed slot.
    private unsafe void Render(SharedSurface back, bool checkDevice)
    {
        if (checkDevice)
            _device9!.CheckDeviceState(_hwnd);
        // mpv retains a timed-out frame as its current frame. A coalesced wakeup
        // can therefore require a redraw even when Update no longer reports Frame.
        _context!.Update();
        _context.Render(new(back.Texture.NativePointer), new() { DisableTargetTimeBlocking = true });
        _immediate!.End(_completion!);
        _immediate.Flush();
        while (!_stopped)
        {
            int completed = 0;
            Result status = _immediate.GetData(_completion!, (nint)(&completed), sizeof(int), AsyncGetDataFlags.None);
            status.CheckError();
            if (status == Result.Ok && completed != 0)
                return;
            Thread.Sleep(1);
        }
    }

    private void Resize()
    {
        ClearSurfaces();
        _size = view.PixelSize;
        _front = new SharedSurface(_device9!, _device!, _size);
        _back = new SharedSurface(_device9!, _device!, _size);
    }

    private void ClearSurfaces()
    {
        if (_front is null && _back is null)
            return;
        try
        {
            _image.Lock();
            try { _image.SetBackBuffer(D3DResourceType.IDirect3DSurface9, 0); }
            finally { _image.Unlock(); }
        }
        finally
        {
            _front?.Dispose();
            _back?.Dispose();
            _front = _back = null;
        }
    }

    public void Dispose()
    {
        _stopped = true;
        _image.IsFrontBufferAvailableChanged -= FrontBufferChanged;
        CompositionTarget.Rendering -= RetryPresentation;
        // Posted presentations observe _stopped. Joining the worker needs no UI continuation.
        _worker?.GetAwaiter().GetResult();
        try
        {
            _context?.Dispose();
            _visual.Source = null;
            ClearSurfaces();
        }
        finally
        {
            _completion?.Dispose();
            _immediate?.Dispose();
            _device?.Dispose();
            _device9?.Dispose();
        }
    }

    private sealed class SharedSurface : IDisposable
    {
        private readonly D9.IDirect3DTexture9 _owner;
        internal D9.IDirect3DSurface9 Surface { get; }
        internal ID3D11Texture2D Texture { get; }

        internal SharedSurface(D9.IDirect3DDevice9Ex d9, ID3D11Device d11, (int Width, int Height) size)
        {
            // A legacy D3D9 share handle is borrowed from the texture and must not be closed.
            nint share = 0;
            _owner = d9.CreateTexture((uint)size.Width, (uint)size.Height, 1,
                D9.Usage.RenderTarget, D9.Format.A8R8G8B8, D9.Pool.Default, ref share);
            try
            {
                Surface = _owner.GetSurfaceLevel(0);
                Texture = d11.OpenSharedResource<ID3D11Texture2D>(share);
            }
            catch
            {
                Surface?.Dispose();
                _owner.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            Texture.Dispose();
            Surface.Dispose();
            _owner.Dispose();
        }
    }

    [LibraryImport("user32")]
    private static partial nint MonitorFromWindow(nint hwnd, uint flags);
}
