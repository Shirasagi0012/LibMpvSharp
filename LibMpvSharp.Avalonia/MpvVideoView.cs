using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Media;
using Avalonia.Platform;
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
    public static readonly StyledProperty<MpvPlayer?> PlayerProperty =
        AvaloniaProperty.Register<MpvVideoView, MpvPlayer?>(nameof(Player));
    public static readonly StyledProperty<MpvAvaloniaBackend> BackendProperty =
        AvaloniaProperty.Register<MpvVideoView, MpvAvaloniaBackend>(nameof(Backend));
    public static readonly StyledProperty<MpvHdrMode> HdrModeProperty =
        AvaloniaProperty.Register<MpvVideoView, MpvHdrMode>(nameof(HdrMode));
    public static readonly DirectProperty<MpvVideoView, bool> IsHdrOutputActiveProperty =
        AvaloniaProperty.RegisterDirect<MpvVideoView, bool>(nameof(IsHdrOutputActive), v => v.IsHdrOutputActive);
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
    private MpvClient? _client;
    private TaskCompletionSource? _detaching;
    private Presenter? _presenter;
    private Presenter? _starting;
    private string? _suspendedTrack;
    private Control? _child;
    private CancellationTokenSource? _transition;
    private bool _scheduled, _dirty;
    private Exception? _failure;
    private readonly HashSet<(MpvAvaloniaBackend Backend, bool Hdr)> _failedAttempts = [];
    private MpvAvaloniaBackend? _active;
    private bool _ready, _hdrActive;
    private Exception? _error;

    /// <summary>The player displayed by this view. Its lifetime belongs to the caller.</summary>
    public MpvPlayer? Player { get => GetValue(PlayerProperty); set => SetValue(PlayerProperty, value); }

    /// <summary>Clears the player and waits for the view to release its presenter and client.</summary>
    public Task DetachAsync()
    {
        Dispatcher.UIThread.VerifyAccess();
        SetCurrentValue(PlayerProperty, null);
        if (!_scheduled && _client != null) Schedule();
        if (!_scheduled) return Task.CompletedTask;
        return (_detaching ??= new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    }
    public MpvAvaloniaBackend Backend { get => GetValue(BackendProperty); set => SetValue(BackendProperty, value); }
    public MpvHdrMode HdrMode { get => GetValue(HdrModeProperty); set => SetValue(HdrModeProperty, value); }
    /// <summary>Whether the managed presenter is submitting extended-linear HDR video.</summary>
    public bool IsHdrOutputActive => _hdrActive;
    internal void SetHdrActive(bool active) => SetAndRaise(IsHdrOutputActiveProperty, ref _hdrActive, active);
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
    internal bool IsWayland => _root?.PlatformImpl?.TryGetFeature<IWaylandOptionsToplevelImplFeature>() != null;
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
        if (_presenter is OpenGlPresenter { Client.IsDisposed: false } gl && _suspendedTrack == null)
        {
            try { _suspendedTrack = SuspendVideo(gl.Client); }
            catch (ObjectDisposedException) when (gl.Client.IsDisposed) { }
        }
        ElementComposition.SetElementChildVisual(this, null);
        Schedule();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        (_starting ?? _presenter)?.Hdr?.ObserveSurface(context);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PlayerProperty || change.Property == BackendProperty ||
            change.Property == NativeDisplayProviderProperty ||
            (change.Property == HdrModeProperty && Backend != MpvAvaloniaBackend.NativeWindow) ||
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
        Schedule(resetFailures: false);
        _failedAttempts.Add((presenter.Backend, true));
        if (presenter.Hdr?.Requested == null)
            _failedAttempts.Add((presenter.Backend, false));
        _failure = error;
    }

    private void Schedule(bool resetFailures = true)
    {
        if (resetFailures) _failedAttempts.Clear();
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
        finally
        {
            _scheduled = false;
            var detaching = _detaching;
            _detaching = null;
            if (Player != null)
                detaching?.TrySetCanceled();
            else if (_error != null)
                detaching?.TrySetException(_error);
            else
                detaching?.TrySetResult();
        }
    }

    private async Task SwitchAsync(CancellationToken token)
    {
        var failure = _failure;
        var next = _root == null ? null : Player;
        var old = _presenter;
        _presenter = null;
        SetAndRaise(LastErrorProperty, ref _error, null);

        // Keep pumping the window dispatcher while mpv switches VOs (Win32 can send synchronous messages).
        try
        {
            try
            {
                if (_suspendedTrack == null && old is { Client.IsDisposed: false })
                    _suspendedTrack = await Task.Run(() => SuspendVideo(old.Client));
            }
            finally
            {
                if (old != null) await ReleasePresenterAsync(old);
            }
            if (_client != null && _client.Player != Player)
            {
                await ResumeVideo(useNullOutput: true);
                await _client.DisposeAsync();
                _client = null;
            }
        }
        finally
        {
            SetAndRaise(IsReadyProperty, ref _ready, false);
            SetAndRaise(ActiveBackendProperty, ref _active, null);
        }
        token.ThrowIfCancellationRequested();
        // A detached view keeps its client's selection suspended until a replacement VO exists.
        if (next == null) return;
        var client = _client ??= next.CreateClient();
        if (_suspendedTrack == null)
            _suspendedTrack = await Task.Run(() => SuspendVideo(client));

        await AttachAsync(client, failure, token);
    }

    private async Task AttachAsync(MpvClient client, Exception? failure, CancellationToken token)
    {
        var volume = _root?.PlatformImpl?.TryGetFeature<IPlatformSurfaceColorVolumeFeature>();
        // Shared textures let mpv render off the UI thread. The Skia presenter
        // reports a swap when the compositor consumes the frame.
        var preferSharedTextures = OperatingSystem.IsWindows() || (OperatingSystem.IsLinux() && IsWayland);
        MpvAvaloniaBackend[] candidates = Backend != MpvAvaloniaBackend.Auto ? [Backend]
            : preferSharedTextures
                ? [MpvAvaloniaBackend.SkiaCustomVisual, MpvAvaloniaBackend.CompositionSurface, MpvAvaloniaBackend.OpenGl]
                : [MpvAvaloniaBackend.OpenGl];

        var attempts = new List<(MpvAvaloniaBackend Backend, bool Hdr)>();
        if (HdrMode == MpvHdrMode.Auto && volume != null && Backend != MpvAvaloniaBackend.NativeWindow)
        {
            attempts.AddRange(candidates.Select(b => (b, true)));
            if (Backend == MpvAvaloniaBackend.Auto && OperatingSystem.IsLinux() && !preferSharedTextures)
                attempts.AddRange([(MpvAvaloniaBackend.SkiaCustomVisual, true), (MpvAvaloniaBackend.CompositionSurface, true)]);
        }
        attempts.AddRange(candidates.Select(b => (b, false)));
        attempts.RemoveAll(_failedAttempts.Contains);
        if (attempts.Count == 0)
            throw failure ?? new PlatformNotSupportedException("No compatible video presenter.");
        MpvAvaloniaBackend backend = attempts[0].Backend;
        for (int i = 0; i < attempts.Count; i++)
        {
            backend = attempts[i].Backend;
            Presenter presenter = backend switch
            {
                MpvAvaloniaBackend.OpenGl => new OpenGlPresenter(this, client),
                MpvAvaloniaBackend.NativeWindow => new NativePresenter(this, client, NativeVo),
                MpvAvaloniaBackend.CompositionSurface or MpvAvaloniaBackend.SkiaCustomVisual =>
                    new GpuPresenter(this, client, backend == MpvAvaloniaBackend.SkiaCustomVisual),
                _ => throw new ArgumentOutOfRangeException(nameof(Backend))
            };
            try
            {
                _starting = presenter;
                presenter.Backend = backend;
                if (attempts[i].Hdr)
                    presenter.Hdr = new(this, presenter, _root!, volume!);
                if (backend != MpvAvaloniaBackend.NativeWindow)
                    await Task.Run(() => client.SetProperty("vo", "libmpv"));
                token.ThrowIfCancellationRequested();
                await presenter.StartAsync(token);
                token.ThrowIfCancellationRequested();
                _presenter = presenter;
                await ResumeVideo();
                break;
            }
            catch (Exception) when (i < attempts.Count - 1 && !token.IsCancellationRequested)
            {
                _failedAttempts.Add(attempts[i]);
                await ReleasePresenterAsync(presenter);
            }
            catch
            {
                await ReleasePresenterAsync(presenter);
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

    private async ValueTask ReleasePresenterAsync(Presenter presenter)
    {
        try { await presenter.CloseAsync(); }
        catch
        {
            _presenter = presenter;
            throw;
        }
        _presenter = null;
    }

    private async Task ResumeVideo(bool useNullOutput = false)
    {
        if (_suspendedTrack is { } track && track != "no" && _client is { IsDisposed: false } client)
            await Task.Run(() =>
            {
                if (useNullOutput) client.SetProperty("vo", "null");
                client.SetProperty("vid", track);
            });
        _suspendedTrack = null;
    }

    private static string SuspendVideo(MpvClient client)
    {
        var selection = client.GetPropertyString("options/vid");
        client.SetProperty("vid", "no");
        return selection;
    }
}

internal abstract class Presenter(MpvVideoView view, MpvClient client) : IAsyncDisposable
{
    protected MpvVideoView View { get; } = view;
    public MpvClient Client { get; } = client;
    internal MpvAvaloniaBackend Backend { get; set; }
    internal HdrPlayback? Hdr { get; set; }
    protected MpvVideoRenderer Renderer => Hdr == null ? MpvVideoRenderer.Auto : MpvVideoRenderer.GpuNext;
    private bool _rendererReleased;

    internal async ValueTask CloseAsync()
    {
        try
        {
            if (!_rendererReleased)
            {
                await DisposeAsync();
                _rendererReleased = true;
            }
        }
        finally
        {
            Hdr?.Dispose();
            Hdr = null;
        }
    }
    public abstract Task StartAsync(CancellationToken cancellation);
    public abstract void Redraw();
    public abstract ValueTask DisposeAsync();
    protected void ReportError(Exception error) => Dispatcher.UIThread.Post(() => View.Failed(this, error));
}

internal sealed class UiDispatcher : IMpvEventDispatcher
{
    public static UiDispatcher Instance { get; } = new();
    public bool TryPost(Action callback) =>
        Dispatcher.UIThread.InvokeAsync(callback, DispatcherPriority.Send).Status != DispatcherOperationStatus.Aborted;
}
