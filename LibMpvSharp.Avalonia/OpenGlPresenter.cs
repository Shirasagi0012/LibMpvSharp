using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Platform;

namespace LibMpvSharp.Avalonia;

internal sealed class OpenGlPresenter(MpvVideoView view, MpvClient client) : Presenter(view, client)
{
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private VideoControl? _control;

    public override async Task StartAsync(CancellationToken cancellation)
    {
        _control = new VideoControl(this);
        View.SetChild(_control);
        // OpenGlControlBase logs platform initialization failures without invoking a virtual failure hook.
        await _initialized.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellation);
    }

    public override void Redraw() => _control?.Redraw();

    private async Task ObserveUpdates(Task registration)
    {
        try { await registration.ConfigureAwait(false); }
        catch (Exception error) { ReportError(error); }
    }

    public override ValueTask DisposeAsync()
    {
        View.SetChild(null);
        _control?.VerifyReleased();
        _control = null;
        return default;
    }

    private sealed class VideoControl(OpenGlPresenter presenter) : OpenGlControlBase
    {
        private MpvOpenGlRenderContext? _context;
        private DisplayConnection? _display;
        private GlWhiteScale? _normalize;
        private bool _contextLost;

        private static readonly PlatformSurfaceColorFormat Linear = new(PlatformPixelEncoding.RgbaF16, PlatformColorSpace.ScRgbLinear);

        public void Redraw()
        {
            RequestedColorFormat = presenter.Hdr?.Requested == null ? PlatformSurfaceColorFormat.Unmanaged : Linear;
            RequestNextFrameRendering();
        }

        public void VerifyReleased()
        {
            if (_context != null)
                throw new InvalidOperationException("Avalonia could not make the original OpenGL context current to release the mpv renderer.");
        }

        protected override void OnOpenGlInit(GlInterface gl)
        {
            if (_contextLost) return;
            try
            {
                _display = DisplayConnection.Open(presenter.View.IsX11, presenter.View.NativeDisplayProvider);
                _context = presenter.Client.Player.CreateOpenGlRenderContext(_display.Options(gl.GetProcAddress, presenter.Renderer));
                _ = presenter.ObserveUpdates(_context.SetUpdateCallback(UiDispatcher.Instance, RequestNextFrameRendering));
                presenter._initialized.TrySetResult();
            }
            catch (Exception e)
            {
                Release();
                presenter._initialized.TrySetException(e);
            }
        }

        protected override void OnOpenGlRender(GlInterface gl, int fb)
        {
            if (_contextLost || _context == null) return;
            try
            {
                var size = presenter.View.TargetSize;
                var requested = presenter.Hdr?.Requested;
                if (requested != null && ActiveColorFormat != Linear && presenter.View.Backend == MpvAvaloniaBackend.Auto)
                    throw new NotSupportedException("The OpenGL swapchain could not allocate an FP16 framebuffer.");
                var target = ActiveColorFormat == Linear ? requested : null;
                presenter.Hdr?.Options.Apply(target);
                _context.Update();
                _context.Render(new(fb, size.Width, size.Height, ActiveColorFormat == Linear ? GlConsts.GL_RGBA16F : 0),
                    new() { FlipY = true, DisableTargetTimeBlocking = true });
                if (target != null && target.ScRgbScale != 1)
                    (_normalize ??= new(gl)).Apply(fb, size, target.ScRgbScale);
                _context.ReportSwap();
                presenter.Hdr?.Report(target != null);
            }
            catch (Exception e) { presenter.ReportError(e); }
        }

        protected override void OnOpenGlDeinit(GlInterface gl)
        {
            if (_contextLost) return;
            try { _normalize?.Dispose(); }
            finally
            {
                _normalize = null;
                Release();
            }
        }

        protected override void OnOpenGlLost()
        {
            // Unregistering updates is safe after Avalonia has discarded the original GL context.
            _contextLost = true;
            _normalize = null;
            _context?.SetUpdateSignal(null);
            presenter.ReportError(new InvalidOperationException("The video OpenGL context was lost."));
        }

        private void Release()
        {
            _context?.Dispose();
            _context = null;
            _display?.Dispose();
            _display = null;
        }
    }
}
