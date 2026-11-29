using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LibMpvSharp.Demo.Shared;

/// <summary>UI-thread playback model. Owns the player, its control client, and the window's settings.</summary>
public partial class PlayerViewModel<TBackend> : ObservableObject, IDisposable where TBackend : struct, Enum
{
    private readonly IUiDispatcher _dispatcher;
    private readonly IFilePickerService _filePicker;
    private readonly SettingsStore _store;
    private readonly List<IDisposable> _observations = [];
    private PlayerSettings _settings;
    private Timer? _statsTimer;
    private string? _pendingPath;
    private bool _viewReady;
    private bool _resumeAfterSeek;
    private bool _disposed;

    public PlayerViewModel(IUiDispatcher dispatcher, IFilePickerService filePicker, SettingsStore settingsStore,
        Action<MpvPlayerConfiguration>? configure = null)
    {
        _dispatcher = dispatcher;
        _filePicker = filePicker;
        _store = settingsStore;
        _settings = settingsStore.Load();
        _settings = _settings with { Backend = SelectedBackend.ToString() };
        MpvPlayer? player = null;
        try
        {
            player = MpvPlayer.Create(config =>
            {
                config.SetOption("vo", "libmpv");
                config.SetOption("osd-level", "0");
                foreach (var (name, value) in ChangedPlaybackOptions(_settings, previous: null))
                    config.SetOption(name, value);
                configure?.Invoke(config);
            });
            Client = player.CreateClient(options: new MpvClientOptions { EventDispatcher = new EventDispatcher(dispatcher) });
            ObservePlayback();
        }
        catch
        {
            try { player?.Dispose(); }
            finally { _store.Dispose(); }
            throw;
        }
    }

    public MpvPlayer Player => Client.Player;
    public MpvClient Client { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(PositionText))]
    public partial double Position { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(DurationText))]
    public partial double Duration { get; private set; }

    [ObservableProperty]
    public partial bool IsSeeking { get; private set; }

    [ObservableProperty]
    public partial bool IsSeekable { get; private set; }

    [ObservableProperty]
    public partial bool IsPaused { get; private set; }

    [ObservableProperty]
    public partial bool IsAtEof { get; private set; }

    [ObservableProperty]
    public partial bool IsIdle { get; private set; } = true;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial bool HasMedia { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial string? FileName { get; private set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial string? MediaTitle { get; private set; }

    [ObservableProperty]
    public partial MediaStats Stats { get; private set; } = MediaStats.Empty;

    public string PositionText => MediaStats.FormatTime(Position);
    public string DurationText => MediaStats.FormatTime(Duration);
    public string SpeedText => Speed.ToString("0.0#", CultureInfo.InvariantCulture) + "x";
    public string WindowTitle => HasMedia ? FileName ?? MediaTitle ?? "LibMpvSharp" : "LibMpvSharp";

    private void ObservePlayback()
    {
        Client.FileLoaded += OnFileLoaded;
        Client.EndFile += OnEndFile;
        Client.VideoReconfig += OnReconfig;
        Client.AudioReconfig += OnReconfig;
        _observations.Add(Client.ObservePropertyBool("pause", change => IsPaused = change.GetValueOrDefault(IsPaused)));
        _observations.Add(Client.ObservePropertyBool("eof-reached", change => IsAtEof = change.GetValueOrDefault(false)));
        _observations.Add(Client.ObservePropertyBool("idle-active", change => IsIdle = change.GetValueOrDefault(true)));
        _observations.Add(Client.ObservePropertyBool("seekable", change => IsSeekable = change.GetValueOrDefault(false)));
        _observations.Add(Client.ObservePropertyString("media-title", change => MediaTitle = change.GetValueOrDefault(null)));
        _observations.Add(Client.ObservePropertyString("filename", change => FileName = change.GetValueOrDefault(null)));
        _observations.Add(Client.ObservePropertyDouble("duration", change => Duration = change.GetValueOrDefault(0)));
        _observations.Add(Client.ObservePropertyDouble("time-pos", change =>
        {
            if (!IsSeeking)
                Position = change.GetValueOrDefault(0);
        }));
        _observations.Add(Client.ObservePropertyDouble("volume", change =>
        {
            if (change.TryGetValue(out double value))
                UpdateSettings(_settings with { Volume = value }, nameof(Volume), fromClient: true);
        }));
        _observations.Add(Client.ObservePropertyBool("mute", change =>
        {
            if (change.TryGetValue(out bool value))
                UpdateSettings(_settings with { Muted = value }, nameof(Muted), fromClient: true);
        }));
        _observations.Add(Client.ObservePropertyDouble("speed", change =>
        {
            if (change.TryGetValue(out double value))
                UpdateSettings(_settings with { Speed = value }, nameof(Speed), fromClient: true);
        }));
    }

    private void OnFileLoaded(object? sender, EventArgs args)
    {
        HasMedia = true;
        RefreshStats();
    }

    private void OnEndFile(object? sender, MpvEndFileEventArgs args)
    {
        HasMedia = false;
        IsSeeking = false;
        RefreshStats();
    }

    private void OnReconfig(object? sender, EventArgs args) => RefreshStats();

    private void RefreshStats()
    {
        // A new file or output configuration invalidates any in-flight snapshot.
        Interlocked.Exchange(ref _statsTimer, null)?.Dispose();
        if (_disposed || !ShowStats || !HasMedia)
        {
            Stats = MediaStats.Empty;
            return;
        }

        Timer? timer = null;
        timer = new Timer(_ => ReadStats(timer!));
        Volatile.Write(ref _statsTimer, timer);
        timer.Change(0, Timeout.Infinite);
    }

    private void ReadStats(Timer timer)
    {
        if (Volatile.Read(ref _statsTimer) != timer)
            return;
        try
        {
            var snapshot = MediaStats.Read(Client);
            if (Volatile.Read(ref _statsTimer) != timer)
                return;
            _dispatcher.Post(() =>
            {
                if (_statsTimer != timer)
                    return;
                Stats = snapshot;
                // Rearm after delivery so a busy UI never accumulates ticks.
                if (_statsTimer == timer)
                    timer.Change(250, Timeout.Infinite);
            });
        }
        catch (ObjectDisposedException) when (Volatile.Read(ref _statsTimer) != timer)
        {
            // Closing the window can dispose the client during a property read.
        }
    }

    [RelayCommand]
    public async Task OpenFileAsync(CancellationToken cancellationToken = default)
    {
        var path = await _filePicker.PickVideoFileAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(path) || cancellationToken.IsCancellationRequested)
            return;

        if (_dispatcher.CheckAccess())
            LoadFile(path);
        else
            _dispatcher.Post(() => LoadFile(path));
    }

    [RelayCommand]
    public void LoadFile(string path)
    {
        if (_disposed || string.IsNullOrWhiteSpace(path))
            return;
        if (!_viewReady)
        {
            _pendingPath = path;
            return;
        }

        Client.Command("loadfile", path, "replace");
        Client.SetProperty("pause", false);
        UpdateSettings(_settings with { LastFilePath = path }, nameof(LastFilePath));
    }

    [RelayCommand]
    public void NotifyViewReady()
    {
        _viewReady = true;
        if (_pendingPath is { } path)
        {
            _pendingPath = null;
            LoadFile(path);
        }
    }

    [RelayCommand]
    public void TogglePlayPause()
    {
        if (!HasMedia)
            return;
        if (Client.TryGetPropertyBool("eof-reached", out bool eof) && eof)
        {
            Client.Command("seek", "0", "absolute");
            Client.SetProperty("pause", false);
        }
        else
        {
            Client.Command("cycle", "pause");
        }
    }

    [RelayCommand]
    public void StepForward()
    {
        if (HasMedia)
            Client.Command("frame-step");
    }

    [RelayCommand]
    public void StepBackward()
    {
        if (HasMedia && IsSeekable)
            Client.Command("frame-back-step");
    }

    [RelayCommand]
    public void SeekRelative(double seconds)
    {
        if (HasMedia && IsSeekable && double.IsFinite(seconds))
            Client.Command("seek", seconds.ToString(CultureInfo.InvariantCulture), "relative");
    }

    public void BeginSeek()
    {
        if (IsSeeking || !HasMedia || !IsSeekable)
            return;
        _resumeAfterSeek = !IsPaused || IsAtEof;
        IsSeeking = true;
    }

    public void UpdateSeekPosition(double seconds)
    {
        if (IsSeeking && double.IsFinite(seconds))
            Position = Duration > 0 ? Math.Clamp(seconds, 0, Duration) : Math.Max(0, seconds);
    }

    public void EndSeek(double seconds)
    {
        if (!IsSeeking)
            return;
        try
        {
            UpdateSeekPosition(seconds);
            if (IsSeekable && double.IsFinite(seconds))
            {
                Client.Command("seek", Position.ToString(CultureInfo.InvariantCulture), "absolute");
                if (_resumeAfterSeek)
                    Client.SetProperty("pause", false);
            }
        }
        finally
        {
            IsSeeking = false;
        }
    }

    [RelayCommand]
    public void AdjustVolume(double delta) => Volume += delta;

    [RelayCommand]
    public void ToggleMute() => Muted = !Muted;

    [RelayCommand]
    public void SetSpeed(double speed) => Speed = speed;

    [RelayCommand]
    public void ToggleStats() => ShowStats = !ShowStats;

    [RelayCommand]
    public void ToggleSettings() => ShowSettings = !ShowSettings;

    public void Dispose()
    {
        if (_disposed)
            return;
        Interlocked.Exchange(ref _statsTimer, null)?.Dispose();
        try { Player.Dispose(); }
        catch when (!Player.IsDisposed)
        {
            // The view may still own its renderer. Keep the model usable until it detaches.
            RefreshStats();
            throw;
        }
        Client.FileLoaded -= OnFileLoaded;
        Client.EndFile -= OnEndFile;
        Client.VideoReconfig -= OnReconfig;
        Client.AudioReconfig -= OnReconfig;
        foreach (var observation in _observations)
            observation.Dispose();
        _observations.Clear();
        _store.Dispose();
        _disposed = true;
    }

    private sealed class EventDispatcher(IUiDispatcher dispatcher) : IMpvEventDispatcher
    {
        public bool TryPost(Action callback)
        {
            dispatcher.Post(callback);
            return true;
        }
    }
}
