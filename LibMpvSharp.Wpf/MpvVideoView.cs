using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LibMpvSharp.Wpf;

/// <summary>Displays video from a player owned by the caller.</summary>
public sealed class MpvVideoView : FrameworkElement
{
    public static readonly DependencyProperty PlayerProperty = DependencyProperty.Register(
        nameof(Player), typeof(MpvPlayer), typeof(MpvVideoView), new PropertyMetadata(null, OnInputChanged));
    public static readonly DependencyProperty BackendProperty = DependencyProperty.Register(
        nameof(Backend), typeof(MpvWpfBackend), typeof(MpvVideoView), new PropertyMetadata(MpvWpfBackend.Auto, OnInputChanged),
        value => Enum.IsDefined((MpvWpfBackend)value));
    public static readonly DependencyProperty NativeVoProperty = DependencyProperty.Register(
        nameof(NativeVo), typeof(string), typeof(MpvVideoView), new PropertyMetadata("gpu-next", OnInputChanged));
    public static readonly DependencyProperty BackgroundProperty = Panel.BackgroundProperty.AddOwner(
        typeof(MpvVideoView), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyPropertyKey ActiveBackendKey = DependencyProperty.RegisterReadOnly(
        nameof(ActiveBackend), typeof(MpvWpfBackend?), typeof(MpvVideoView), new PropertyMetadata(null));
    private static readonly DependencyPropertyKey IsReadyKey = DependencyProperty.RegisterReadOnly(
        nameof(IsReady), typeof(bool), typeof(MpvVideoView), new PropertyMetadata(false));
    private static readonly DependencyPropertyKey LastErrorKey = DependencyProperty.RegisterReadOnly(
        nameof(LastError), typeof(Exception), typeof(MpvVideoView), new PropertyMetadata(null));
    public static readonly DependencyProperty ActiveBackendProperty = ActiveBackendKey.DependencyProperty;
    public static readonly DependencyProperty IsReadyProperty = IsReadyKey.DependencyProperty;
    public static readonly DependencyProperty LastErrorProperty = LastErrorKey.DependencyProperty;

    private readonly Decorator _host = new();
    private readonly ConditionalWeakTable<MpvPlayer, string> _suspendedTracks = new();
    private IVideoPresenter? _presenter;
    private MpvClient? _attachedClient;
    private Window? _window;
    private DispatcherOperation? _pending;
    private bool _retryingDevice;

    public MpvVideoView()
    {
        AddVisualChild(_host);
        AddLogicalChild(_host);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public MpvPlayer? Player { get => (MpvPlayer?)GetValue(PlayerProperty); set => SetValue(PlayerProperty, value); }
    public MpvWpfBackend Backend { get => (MpvWpfBackend)GetValue(BackendProperty); set => SetValue(BackendProperty, value); }
    public string NativeVo { get => (string)GetValue(NativeVoProperty); set => SetValue(NativeVoProperty, value); }
    public Brush? Background { get => (Brush?)GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public MpvWpfBackend? ActiveBackend => (MpvWpfBackend?)GetValue(ActiveBackendProperty);
    public bool IsReady => (bool)GetValue(IsReadyProperty);
    public Exception? LastError => (Exception?)GetValue(LastErrorProperty);

    public event EventHandler? Ready;

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? _host : throw new ArgumentOutOfRangeException(nameof(index));
    protected override System.Collections.IEnumerator LogicalChildren
    {
        get { yield return _host; }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _host.Measure(availableSize);
        // The layout slot determines video resolution, including in an auto-sized panel.
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _host.Arrange(new Rect(finalSize));
        return finalSize;
    }

    protected override void OnRender(DrawingContext drawingContext) =>
        drawingContext.DrawRectangle(Background, null, new Rect(RenderSize));

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _presenter?.Redraw();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _presenter?.Redraw();
    }

    internal (int Width, int Height) PixelSize
    {
        get
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            return (Math.Max(1, (int)Math.Ceiling(RenderSize.Width * dpi.DpiScaleX)),
                    Math.Max(1, (int)Math.Ceiling(RenderSize.Height * dpi.DpiScaleY)));
        }
    }

    private static void OnInputChanged(DependencyObject obj, DependencyPropertyChangedEventArgs args)
    {
        var view = (MpvVideoView)obj;
        if (args.Property != NativeVoProperty || view.Backend == MpvWpfBackend.NativeWindow)
            view.ScheduleAttach();
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        _window = Window.GetWindow(this);
        if (_window is not null)
            _window.Closing += OnWindowClosing;
        ScheduleAttach();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (_window is not null)
            _window.Closing -= OnWindowClosing;
        _window = null;
        Stop();
    }

    private void OnWindowClosing(object? sender, CancelEventArgs args)
    {
        // Release the child HWND before its parent. A cancelled close will reattach.
        Stop();
        ScheduleAttach();
    }

    private void Stop()
    {
        _pending?.Abort();
        _pending = null;
        try
        {
            Detach();
            SetValue(LastErrorKey, null);
        }
        catch (Exception error)
        {
            SetValue(LastErrorKey, error);
        }
    }

    private void ScheduleAttach()
    {
        if (!IsLoaded || _pending is not null)
            return;

        _pending = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _pending = null;
            _retryingDevice = false;
            Switch(Backend);
        });
    }

    private void Switch(MpvWpfBackend backend)
    {
        try
        {
            Detach();
            SetValue(LastErrorKey, null);
            if (!IsLoaded || PresentationSource.FromVisual(this) is null || Player is not { } player)
                return;

            var client = player.CreateClient();
            _attachedClient = client;
            SuspendVideo(client);
            if (backend == MpvWpfBackend.Auto)
            {
                backend = MpvWpfBackend.D3D11Image;
                try { Attach(client, backend); }
                catch
                {
                    ReleasePresenter();
                    backend = MpvWpfBackend.Software;
                    Attach(client, backend);
                }
            }
            else
            {
                Attach(client, backend);
            }

            var vid = _suspendedTracks.TryGetValue(player, out var saved) ? saved : "auto";
            if (vid != "no")
                SetVideo(client, vid);
            _suspendedTracks.Remove(player);
            _presenter!.Redraw();
            SetValue(ActiveBackendKey, backend);
            SetValue(IsReadyKey, true);
        }
        catch (Exception error)
        {
            try { Detach(); }
            catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
            SetValue(LastErrorKey, error);
            return;
        }

        Ready?.Invoke(this, EventArgs.Empty);
    }

    private void Attach(MpvClient client, MpvWpfBackend backend)
    {
        if (backend != MpvWpfBackend.NativeWindow)
            client.SetProperty("vo", "libmpv");
        _presenter = backend switch
        {
            MpvWpfBackend.D3D11Image => new D3DImagePresenter(this, client.Player),
            MpvWpfBackend.NativeWindow => new NativeWindowPresenter(client, NativeVo),
            MpvWpfBackend.Software => new SoftwarePresenter(this, client.Player),
            _ => throw new ArgumentOutOfRangeException(nameof(backend)),
        };
        _host.Child = _presenter.Visual;
        _presenter.Attach();
    }

    internal async Task ObserveUpdates(IVideoPresenter presenter, Task registration)
    {
        try { await registration.ConfigureAwait(false); }
        catch (Exception error) { PresenterFailed(presenter, error); }
    }

    internal void PresenterFailed(IVideoPresenter presenter, Exception error, bool deviceLost = false)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_presenter != presenter || _pending is not null)
                return;
            if (deviceLost && (!_retryingDevice || presenter is D3DImagePresenter { HasPresented: true }))
            {
                _retryingDevice = true;
                Switch(Backend);
            }
            else if (presenter is D3DImagePresenter && Backend == MpvWpfBackend.Auto)
            {
                Switch(MpvWpfBackend.Software);
            }
            else
            {
                Stop();
                SetValue(LastErrorKey, error);
            }
        });
    }

    private void SuspendVideo(MpvClient client)
    {
        // Preserve "auto" as well as an explicitly selected track. The live "vid"
        // property resolves "auto" to the current file's track number.
        NativeWindowPresenter.WithWindowMessages(() =>
        {
            string track = client.GetPropertyString("options/vid");
            if (track != "no" || !_suspendedTracks.TryGetValue(client.Player, out _))
                _suspendedTracks.AddOrUpdate(client.Player, track);
            if (track != "no")
                client.SetProperty("vid", "no");
        });
    }

    private void SetVideo(MpvClient client, string track)
    {
        if (_presenter is NativeWindowPresenter)
            NativeWindowPresenter.WithWindowMessages(() => client.SetProperty("vid", track));
        else
            client.SetProperty("vid", track);
    }

    private void Detach()
    {
        SetValue(IsReadyKey, false);
        SetValue(ActiveBackendKey, null);
        try
        {
            if (_attachedClient is { IsDisposed: false } client && _presenter is not null)
                SuspendVideo(client);
        }
        finally
        {
            try { ReleasePresenter(); }
            finally
            {
                _attachedClient?.Dispose();
                _attachedClient = null;
            }
        }
    }

    private void ReleasePresenter()
    {
        var old = _presenter;
        _presenter = null;
        try { old?.Dispose(); }
        finally { _host.Child = null; }
    }
}
