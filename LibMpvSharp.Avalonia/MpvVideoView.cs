using Avalonia;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace LibMpvSharp.Avalonia;

public enum MpvAvaloniaBackend
{
    Auto,
    CompositionSurface,
    SkiaCustomVisual,
    OpenGl,
    NativeWindow
}

/// <summary>Borrowed native display connections. Supply the connection for the active window system.</summary>
public sealed record MpvNativeDisplayProvider(nint X11Display = 0, nint WaylandDisplay = 0);

public sealed class MpvVideoView : Control
{
    public static readonly StyledProperty<MpvClient?> ClientProperty =
        AvaloniaProperty.Register<MpvVideoView, MpvClient?>(nameof(Client));
    public static readonly StyledProperty<MpvAvaloniaBackend> BackendProperty =
        AvaloniaProperty.Register<MpvVideoView, MpvAvaloniaBackend>(nameof(Backend));
    public static readonly StyledProperty<string> NativeVoProperty =
        AvaloniaProperty.Register<MpvVideoView, string>(nameof(NativeVo), "gpu-next");
    public static readonly StyledProperty<MpvNativeDisplayProvider?> NativeDisplayProviderProperty =
        AvaloniaProperty.Register<MpvVideoView, MpvNativeDisplayProvider?>(nameof(NativeDisplayProvider));
    public static readonly DirectProperty<MpvVideoView, MpvAvaloniaBackend?> ActiveBackendProperty =
        AvaloniaProperty.RegisterDirect<MpvVideoView, MpvAvaloniaBackend?>(nameof(ActiveBackend), v => v.ActiveBackend);
    public static readonly DirectProperty<MpvVideoView, bool> IsReadyProperty =
        AvaloniaProperty.RegisterDirect<MpvVideoView, bool>(nameof(IsReady), v => v.IsReady);
    public static readonly DirectProperty<MpvVideoView, Exception?> LastErrorProperty =
        AvaloniaProperty.RegisterDirect<MpvVideoView, Exception?>(nameof(LastError), v => v.LastError);

    private TopLevel? _root;
    private Presenter? _presenter;
    private Presenter? _starting;
    private SuspendedVideo? _suspended;
    private Control? _child;
    private CancellationTokenSource? _transition;
    private bool _scheduled, _dirty;
    private (Presenter Source, Exception Error)? _failure;
    private MpvAvaloniaBackend? _active;
    private bool _ready;
    private Exception? _error;

    /// <summary>The caller owns and initializes the client.</summary>
    public MpvClient? Client { get => GetValue(ClientProperty); set => SetValue(ClientProperty, value); }
    public MpvAvaloniaBackend Backend { get => GetValue(BackendProperty); set => SetValue(BackendProperty, value); }
    public string NativeVo { get => GetValue(NativeVoProperty); set => SetValue(NativeVoProperty, value); }
    public MpvNativeDisplayProvider? NativeDisplayProvider { get => GetValue(NativeDisplayProviderProperty); set => SetValue(NativeDisplayProviderProperty, value); }
    public MpvAvaloniaBackend? ActiveBackend => _active;
    public bool IsReady => _ready;
    public Exception? LastError => _error;
    public event EventHandler? Ready;

    internal PixelSize TargetSize => new(
        Math.Max(1, (int)Math.Round(Bounds.Width * (_root?.RenderScaling ?? 1))),
        Math.Max(1, (int)Math.Round(Bounds.Height * (_root?.RenderScaling ?? 1))));
    internal bool IsX11 => _root?.TryGetPlatformHandle()?.HandleDescriptor == "XID";
    internal Compositor Compositor => ElementComposition.GetElementVisual(this)?.Compositor
        ?? throw new PlatformNotSupportedException("The window has no compositor.");

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _root = TopLevel.GetTopLevel(this);
        if (_root != null) _root.ScalingChanged += ScalingChanged;
        Schedule();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_root != null) _root.ScalingChanged -= ScalingChanged;
        _root = null;
        // OpenGlControlBase destroys its context synchronously when Avalonia detaches the
        // child. Disable its VO before that callback, while the GL context is still usable.
        if (_presenter is OpenGlPresenter { Client.IsInitialized: true } gl && _suspended == null)
        {
            try { _suspended = SuspendedVideo.Capture(gl.Client); }
            catch (ObjectDisposedException) when (gl.Client.IsDisposed) { }
        }
        ElementComposition.SetElementChildVisual(this, null);
        Schedule();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ClientProperty || change.Property == BackendProperty ||
            change.Property == NativeDisplayProviderProperty ||
            (change.Property == NativeVoProperty && Backend == MpvAvaloniaBackend.NativeWindow))
            Schedule();
        if (change.Property == BoundsProperty) (_starting ?? _presenter)?.Redraw();
    }

    private void ScalingChanged(object? sender, EventArgs e) => (_starting ?? _presenter)?.Redraw();
    protected override Size MeasureOverride(Size availableSize)
    {
        _child?.Measure(availableSize);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _child?.Arrange(new Rect(finalSize));
        return finalSize;
    }

    internal void SetChild(Control? child)
    {
        if (_child != null)
        {
            VisualChildren.Remove(_child);
            LogicalChildren.Remove(_child);
        }
        _child = child;
        if (child != null)
        {
            LogicalChildren.Add(child);
            VisualChildren.Add(child);
        }
        InvalidateMeasure();
    }

    internal void Failed(Presenter presenter, Exception error)
    {
        if (_dirty || (presenter != _presenter && presenter != _starting)) return;
        Schedule();
        _failure = (presenter, error);
    }

    private void Schedule()
    {
        SetAndRaise(LastErrorProperty, ref _error, null);
        _dirty = true;
        _failure = null;
        _transition?.Cancel();
        if (_scheduled) return;
        _scheduled = true;
        Dispatcher.UIThread.Post(Reconcile);
    }

    private async void Reconcile()
    {
        try
        {
            while (_dirty)
            {
                _dirty = false;
                using var transition = new CancellationTokenSource();
                _transition = transition;
                try { await SwitchAsync(transition.Token); }
                catch (OperationCanceledException) when (transition.IsCancellationRequested) { }
                catch (Exception e) { SetAndRaise(LastErrorProperty, ref _error, e); }
                finally { _transition = null; }
            }
        }
        finally { _scheduled = false; }
    }

    private async Task SwitchAsync(CancellationToken token)
    {
        var failure = _failure;
        var next = _root == null ? null : Client;
        var old = _presenter;
        _presenter = null;
        SetAndRaise(LastErrorProperty, ref _error, null);

        // Keep pumping the window dispatcher while mpv switches VOs (Win32 can send synchronous messages).
        try
        {
            if (_suspended == null && old?.Client is { IsInitialized: true } previous)
                _suspended = await Task.Run(() => SuspendedVideo.Capture(previous));
        }
        finally
        {
            try
            {
                if (old != null) await old.DisposeAsync();
                if (_suspended != null && _suspended.Client != Client) await ResumeVideo();
            }
            finally
            {
                SetAndRaise(IsReadyProperty, ref _ready, false);
                SetAndRaise(ActiveBackendProperty, ref _active, null);
            }
        }
        token.ThrowIfCancellationRequested();
        // A detached view keeps its client's selection suspended until a replacement VO exists.
        if (next == null) return;
        if (failure is { } failed && (Backend != MpvAvaloniaBackend.Auto || failed.Source is not GpuPresenter))
            throw failed.Error;
        if (_suspended == null)
            _suspended = await Task.Run(() => SuspendedVideo.Capture(next));

        await AttachAsync(next, failure?.Source, token);
    }

    private async Task AttachAsync(MpvClient next, Presenter? failedSource, CancellationToken token)
    {
        MpvAvaloniaBackend[] candidates = Backend != MpvAvaloniaBackend.Auto
            ? [Backend]
            : !OperatingSystem.IsWindows()
                ? [MpvAvaloniaBackend.OpenGl]
                : failedSource switch
                {
                    GpuPresenter { IsSkia: true } => [MpvAvaloniaBackend.CompositionSurface, MpvAvaloniaBackend.OpenGl],
                    GpuPresenter => [MpvAvaloniaBackend.OpenGl],
                    _ => [MpvAvaloniaBackend.SkiaCustomVisual, MpvAvaloniaBackend.CompositionSurface, MpvAvaloniaBackend.OpenGl]
                };

        MpvAvaloniaBackend backend = candidates[0];
        for (int i = 0; i < candidates.Length; i++)
        {
            backend = candidates[i];
            Presenter presenter = backend switch
            {
                MpvAvaloniaBackend.OpenGl => new OpenGlPresenter(this, next),
                MpvAvaloniaBackend.NativeWindow => new NativePresenter(this, next, NativeVo),
                MpvAvaloniaBackend.CompositionSurface or MpvAvaloniaBackend.SkiaCustomVisual =>
                    new GpuPresenter(this, next, backend == MpvAvaloniaBackend.SkiaCustomVisual),
                _ => throw new ArgumentOutOfRangeException(nameof(Backend))
            };
            try
            {
                _starting = presenter;
                if (backend != MpvAvaloniaBackend.NativeWindow)
                    await Task.Run(() => next.SetProperty("vo", "libmpv"));
                token.ThrowIfCancellationRequested();
                await presenter.StartAsync(token);
                token.ThrowIfCancellationRequested();
                _presenter = presenter;
                await ResumeVideo();
                break;
            }
            catch (Exception) when (i < candidates.Length - 1 && !token.IsCancellationRequested)
            {
                _presenter = null;
                await presenter.DisposeAsync();
            }
            catch
            {
                _presenter = null;
                await presenter.DisposeAsync();
                throw;
            }
            finally { _starting = null; }
        }
        token.ThrowIfCancellationRequested();
        _presenter!.Redraw();
        SetAndRaise(ActiveBackendProperty, ref _active, backend);
        SetAndRaise(IsReadyProperty, ref _ready, true);
        Ready?.Invoke(this, EventArgs.Empty);
    }

    private async Task ResumeVideo()
    {
        if (_suspended is not { } video) return;
        if (video.Client.IsInitialized)
            await Task.Run(() => video.Client.SetProperty("vid", video.Selection));
        _suspended = null;
    }

    private sealed record SuspendedVideo(MpvClient Client, string Selection)
    {
        public static SuspendedVideo Capture(MpvClient client)
        {
            var selection = client.GetPropertyString("options/vid");
            client.SetProperty("vid", "no");
            return new(client, selection);
        }
    }
}

internal abstract class Presenter(MpvVideoView view, MpvClient client) : IAsyncDisposable
{
    protected MpvVideoView View { get; } = view;
    public MpvClient Client { get; } = client;
    public abstract Task StartAsync(CancellationToken cancellation);
    public abstract void Redraw();
    public abstract ValueTask DisposeAsync();
    protected void ReportError(Exception error) => Dispatcher.UIThread.Post(() => View.Failed(this, error));
}

internal sealed class UiDispatcher : IMpvEventDispatcher
{
    public static UiDispatcher Instance { get; } = new();
    public bool TryPost(Action callback)
    {
        Dispatcher.UIThread.Post(callback, DispatcherPriority.Send);
        return true;
    }
}
