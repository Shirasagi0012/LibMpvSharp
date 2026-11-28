using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace LibMpvSharp.Avalonia;

public enum MpvHdrMode
{
    /// <summary>Use HDR for PQ and HLG video when the composition target supports it.</summary>
    Auto,
    /// <summary>Use the player's ordinary SDR composition path.</summary>
    Sdr
}

internal sealed record HdrTarget(double WhiteNits, int PeakNits, bool DetectPeak)
{
    public float ScRgbScale => (float)(80 / WhiteNits);

    public static HdrTarget? Resolve(PlatformSurfaceColorVolume? volume, bool hasMaxCll)
    {
        if (volume is not { } v) return null;
        // A relative surface has a known white level but may have no absolute calibration.
        var white = v.ReferenceWhiteNits ?? (v.ReferenceWhiteScale.HasValue ? 203d : (double?)null);
        if (white is not > 0 || !double.IsFinite(white.Value)) return null;
        double peak;
        if (v.ToneMapping == PlatformToneMappingMode.Platform)
            peak = 10000; // Keep the PQ range for the compositor's perceptual mapping.
        else if (v.ToneMapping == PlatformToneMappingMode.Client && v.HeadroomRatio is > 1 && double.IsFinite(v.HeadroomRatio.Value))
            peak = white.Value * v.HeadroomRatio.Value;
        else
            return null;
        return new(white.Value, (int)Math.Clamp(Math.Round(peak), 10, 10000), !hasMaxCll);
    }
}

// Monitor source intent on the UI thread. The render owner consumes an immutable target
// and applies mpv options together with its next framebuffer selection.
internal sealed class HdrPlayback : IDisposable
{
    private readonly MpvVideoView _view;
    private readonly Presenter _presenter;
    private readonly IPlatformSurfaceColorVolumeFeature _volume;
    private readonly HdrContentHint _hint;
    private readonly List<Visual> _ancestors;
    private readonly IDisposable _observation;
    private bool _sourceHdr, _hasMaxCll, _disposed;
    private sealed record Surface(bool Extended, PlatformSurfaceColorVolume Volume);
    private volatile Surface? _surface;
    private int _reported;
    private volatile HdrTarget? _requested;
    internal HdrTarget? Requested => _requested;
    internal HdrOptions Options { get; }

    public HdrPlayback(MpvVideoView view, Presenter presenter, TopLevel root, IPlatformSurfaceColorVolumeFeature volume)
    {
        _view = view;
        _presenter = presenter;
        _volume = volume;
        Options = new(presenter.Client);
        _hint = new(root.PlatformImpl?.TryGetFeature<IPlatformHdrContentFeature>());
        _ancestors = [view, .. view.GetVisualAncestors()];
        _observation = presenter.Client.ObservePropertyNode("video-out-params", change =>
        {
            var map = change.Value?.TryGetMap(out var fields) == true ? fields : null;
            var hdr = map?.GetValueOrDefault("gamma")?.AsString() is "pq" or "hlg";
            var hasMaxCll = map?.GetValueOrDefault("max-cll")?.TryGetDouble(out var maxCll) == true && maxCll > 0;
            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed || (_sourceHdr == hdr && _hasMaxCll == hasMaxCll)) return;
                _sourceHdr = hdr;
                _hasMaxCll = hasMaxCll;
                Refresh();
                _view.InvalidateVisual();
            });
        });
        foreach (var visual in _ancestors) visual.PropertyChanged += OnVisibilityChanged;
        _volume.PreferredColorVolumeChanged += OnVolumeChanged;
    }

    private void OnVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty) Dispatcher.UIThread.Post(Refresh);
    }

    private void OnVolumeChanged(object? sender, EventArgs e)
    {
        Refresh();
        _view.InvalidateVisual();
    }

    private void Refresh()
    {
        if (_disposed) return;
        var visible = _sourceHdr && _view.IsEffectivelyVisible;
        _hint.SetVisible(visible);
        var next = visible && _volume.PreferredColorVolume.HasValue && _surface is { Extended: true } surface
            ? HdrTarget.Resolve(surface.Volume, _hasMaxCll) : null;
        if (_requested == next) return;
        _requested = next;
        _presenter.Redraw();
    }

    // A monitor can report HDR even if the host chose an 8-bit window. Inspect the
    // actual composition layer. Snapshot/raster canvases have no presentation volume.
    public void ObserveSurface(DrawingContext dc)
    {
        if (_sourceHdr && !_disposed) dc.Custom(new SurfaceProbe(this, new Rect(_view.Bounds.Size)));
    }

    private sealed class SurfaceProbe(HdrPlayback owner, Rect bounds) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => false;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }
        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease?.PreferredColorVolume is not { } volume) return;
            var extended = lease.ColorFormat.IsExtendedRange || lease.ColorFormat.ColorSpace == PlatformColorSpace.Rec2020Pq;
            var previous = owner._surface;
            if (previous?.Extended == extended && previous.Volume == volume) return;
            owner._surface = new(extended, volume);
            Dispatcher.UIThread.Post(owner.Refresh);
        }
    }

    public void Report(bool hdr)
    {
        if (Interlocked.Exchange(ref _reported, hdr ? 1 : 0) == (hdr ? 1 : 0)) return;
        Dispatcher.UIThread.Post(() => { if (!_disposed) _view.SetHdrActive(hdr); });
    }

    public void Dispose()
    {
        _disposed = true;
        _observation.Dispose();
        _volume.PreferredColorVolumeChanged -= OnVolumeChanged;
        foreach (var visual in _ancestors) visual.PropertyChanged -= OnVisibilityChanged;
        _hint.SetVisible(false);
        _view.SetHdrActive(false);
        _view.InvalidateVisual();
        Options.Dispose();
    }
}

internal sealed class HdrContentHint(IPlatformHdrContentFeature? feature)
{
    private sealed class Count { public int Value; }
    private static readonly ConditionalWeakTable<IPlatformHdrContentFeature, Count> Windows = new();
    private bool _visible;

    public void SetVisible(bool visible)
    {
        if (feature == null || visible == _visible) return;
        _visible = visible;
        var count = Windows.GetOrCreateValue(feature);
        count.Value += visible ? 1 : -1;
        if (count.Value == 0 || (visible && count.Value == 1))
            feature.SetHdrContent(visible, null); // Only the host knows the whole scene's mastering metadata.
    }
}

internal sealed class HdrOptions(MpvClient client) : IDisposable
{
    private readonly Dictionary<string, MpvNode> _original = new();
    private HdrTarget? _active;

    public void Apply(HdrTarget? target)
    {
        if (_active == target) return;
        if (target == null)
        {
            Restore();
            return;
        }
        if (_active == null)
        {
            Set("target-prim", "bt.709");
            Set("target-trc", "scrgb");
            Set("target-gamut", "bt.2020");
            Set("video-output-levels", "full");
            Set("tone-mapping", "bt.2390");
            Set("inverse-tone-mapping", "no");
            // Avalonia will perform the final display transform.
            if (client.TryGetPropertyString("icc-profile", out var profile) && profile.Length != 0)
                Set("icc-profile", "");
            if (client.TryGetPropertyBool("icc-profile-auto", out var automatic) && automatic)
                Set("icc-profile-auto", "no");
        }
        if (target.PeakNits != _active?.PeakNits)
            Set("target-peak", target.PeakNits.ToString(CultureInfo.InvariantCulture));
        if (target.DetectPeak != _active?.DetectPeak)
            Set("hdr-compute-peak", target.DetectPeak ? "auto" : "no");
        if (target.WhiteNits != _active?.WhiteNits)
            Set("hdr-reference-white", Math.Clamp(Math.Round(target.WhiteNits), 10, 10000).ToString(CultureInfo.InvariantCulture));
        _active = target;
    }

    private void Set(string name, string value)
    {
        if (!_original.ContainsKey(name))
        {
            var previous = client.GetPropertyNode(name);
            // mpv reports an unset gamut as empty but only accepts "auto" when restoring it.
            if (name == "target-gamut" && previous.AsString().Length == 0)
                previous = MpvNode.FromString("auto");
            _original.Add(name, previous);
        }
        client.SetProperty(name, value);
    }

    private void Restore()
    {
        try
        {
            if (client.IsInitialized)
                foreach (var (name, value) in _original)
                    client.SetProperty(name, value);
        }
        catch (ObjectDisposedException) when (client.IsDisposed) { }
        _original.Clear();
        _active = null;
    }

    public void Dispose() => Restore();
}
