using Avalonia.Controls;
using Avalonia.Platform;

namespace LibMpvSharp.Avalonia;

internal sealed class NativePresenter(MpvVideoView view, MpvClient client, string vo) : Presenter(view, client)
{
    private bool _configured;
    private string? _gpuContext;
    private WindowHost? _child;

    public override async Task StartAsync(CancellationToken cancellation)
    {
        if (OperatingSystem.IsLinux() && !View.IsX11)
            throw new PlatformNotSupportedException("The mpv Wayland VO has no --wid embedding contract. Use OpenGl or CompositionSurface.");

        _child = new WindowHost();
        View.SetChild(_child);
        var handle = _child.BorrowHandle();
        long wid = handle.HandleDescriptor switch
        {
            "HWND" => (long)(uint)(nuint)handle.Handle,
            "XID" or "NSView" => handle.Handle.ToInt64(),
            _ => throw new PlatformNotSupportedException($"Unsupported native window handle '{handle.HandleDescriptor}'.")
        };
        _configured = true;
        Client.EndFile += OnEndFile;
        await Task.Run(() =>
        {
            if (handle.HandleDescriptor == "XID")
            {
                _gpuContext = Client.GetPropertyString("gpu-context");
                Client.SetProperty("gpu-context", "x11egl");
            }
            Client.SetProperty("wid", wid);
            Client.SetProperty("vo", vo);
            // mpv accepts unknown driver names in its VO preference list. Resolve the
            // parsed names before re-enabling video, while the file is still recoverable.
            var drivers = Client.GetPropertyNode("option-info/vo/choices").AsArray().Select(n => n.AsString());
            var requested = Client.GetPropertyNode("vo").AsArray().Select(n => n.AsMap()["name"].AsString());
            if (requested.Any() && !requested.Any(name => name.Length == 0 || drivers.Contains(name)))
                throw new NotSupportedException($"This libmpv build has no video output matching '{vo}'.");
        });
    }

    private void OnEndFile(object? sender, MpvEndFileEventArgs e)
    {
        if (e.Error == MpvError.VideoOutputInitFailed)
            ReportError(new MpvException(e.Error, $"mpv could not initialize the embedded '{vo}' video output."));
    }

    public override void Redraw() { }

    public override async ValueTask DisposeAsync()
    {
        Client.EndFile -= OnEndFile;
        try
        {
            if (_configured && Client.IsInitialized)
                await Task.Run(() =>
                {
                    Client.SetProperty("vo", "libmpv");
                    Client.SetProperty("wid", -1L);
                    if (_gpuContext != null) Client.SetProperty("gpu-context", _gpuContext);
                });
        }
        finally
        {
            _child?.Release();
            View.SetChild(null);
        }
    }

    private sealed class WindowHost : NativeControlHost
    {
        private IPlatformHandle? _created;
        private IPlatformHandle? _borrowed;
        private IPlatformHandle? _awaitingDestruction;
        internal IPlatformHandle BorrowHandle() => _borrowed = _created
            ?? throw new PlatformNotSupportedException("Avalonia could not create an embedded native window.");
        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
            => _created = base.CreateNativeControlCore(parent);

        protected override void DestroyNativeControlCore(IPlatformHandle control)
        {
            if (_borrowed == control) _awaitingDestruction = control;
            else base.DestroyNativeControlCore(control);
        }

        internal void Release()
        {
            _borrowed = null;
            if (_awaitingDestruction != null)
                base.DestroyNativeControlCore(_awaitingDestruction);
        }
    }
}
