using System.Globalization;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.Input;

namespace LibMpvSharp.Demo.Shared;

public partial class PlayerViewModel<TBackend>
{
    public static IReadOnlyList<double> SpeedPresets { get; } = [0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 3.0, 4.0];
    public static IReadOnlyList<string> NativeVoPresets { get; } = ["gpu-next", "gpu"];
    public static IReadOnlyList<string> HardwareDecodingPresets { get; } = ["auto-safe", "auto", "d3d11va", "d3d11va-copy", "vaapi", "no"];
    public static IReadOnlyList<string> ScalePresets { get; } = ["spline36", "lanczos", "ewa_lanczossharp", "bilinear"];
    public static IReadOnlyList<string> VideoSyncPresets { get; } = ["audio", "display-resample"];
    public IReadOnlyList<TBackend> AvailableBackends { get; } = Array.AsReadOnly(Enum.GetValues<TBackend>());

    public TBackend SelectedBackend
    {
        get => Enum.TryParse<TBackend>(_settings.Backend, true, out var backend) && Enum.IsDefined(backend)
            ? backend : Enum.TryParse<TBackend>("Auto", out var automatic) ? automatic : AvailableBackends[0];
        set => UpdateSettings(_settings with { Backend = value.ToString() });
    }

    public string NativeVo
    {
        get => _settings.NativeVo;
        set => UpdateSettings(_settings with { NativeVo = value });
    }

    public string HardwareDecoding
    {
        get => _settings.HardwareDecoding;
        set => UpdateSettings(_settings with { HardwareDecoding = value });
    }

    public double Volume
    {
        get => _settings.Volume;
        set => UpdateSettings(_settings with { Volume = value });
    }

    public bool Muted
    {
        get => _settings.Muted;
        set => UpdateSettings(_settings with { Muted = value });
    }

    public double Speed
    {
        get => _settings.Speed;
        set => UpdateSettings(_settings with { Speed = value });
    }

    public bool LoopFile
    {
        get => _settings.LoopFile;
        set => UpdateSettings(_settings with { LoopFile = value });
    }

    public bool KeepOpen
    {
        get => _settings.KeepOpen;
        set => UpdateSettings(_settings with { KeepOpen = value });
    }

    public bool Deband
    {
        get => _settings.Deband;
        set => UpdateSettings(_settings with { Deband = value });
    }

    public bool Interpolation
    {
        get => _settings.Interpolation;
        set => UpdateSettings(_settings with { Interpolation = value });
    }

    public string Scale
    {
        get => _settings.Scale;
        set => UpdateSettings(_settings with { Scale = value });
    }

    public string ToneMapping
    {
        get => _settings.ToneMapping;
        set => UpdateSettings(_settings with { ToneMapping = value });
    }

    public string VideoSync
    {
        get => _settings.VideoSync;
        set => UpdateSettings(_settings with { VideoSync = value });
    }

    public bool AudioPitchCorrection
    {
        get => _settings.AudioPitchCorrection;
        set => UpdateSettings(_settings with { AudioPitchCorrection = value });
    }

    public bool ShowStats
    {
        get => _settings.ShowStats;
        set => UpdateSettings(_settings with { ShowStats = value });
    }

    public bool ShowSettings
    {
        get => _settings.ShowSettings;
        set => UpdateSettings(_settings with { ShowSettings = value });
    }

    public string? LastFilePath => _settings.LastFilePath;

    [RelayCommand]
    public void ResetSettings() => UpdateSettings(new(), string.Empty);

    private void UpdateSettings(PlayerSettings next, [CallerMemberName] string property = "", bool fromClient = false)
    {
        var previous = _settings;
        if (previous == next)
            return;

        if (!fromClient)
        {
            foreach (var (name, value) in ChangedPlaybackOptions(next, previous))
                ApplyPlaybackProperty(name, value);
        }
        // Changing the bound presenter invalidates readiness until the new presenter raises Ready.
        if (next.Backend != previous.Backend || next.NativeVo != previous.NativeVo && next.Backend == "NativeWindow")
            _viewReady = false;
        _settings = next;
        _store.ScheduleSave(next);
        OnPropertyChanged(property);
        if (property == nameof(Speed))
            OnPropertyChanged(nameof(SpeedText));
        if (next.ShowStats != previous.ShowStats)
            RefreshStats();
    }

    private static IEnumerable<(string Name, string Value)> ChangedPlaybackOptions(PlayerSettings current, PlayerSettings? previous)
    {
        if (current.KeepOpen != previous?.KeepOpen)
            yield return ("keep-open", YesNo(current.KeepOpen));
        if (current.HardwareDecoding != previous?.HardwareDecoding)
            yield return ("hwdec", current.HardwareDecoding);
        if (current.Volume != previous?.Volume)
            yield return ("volume", current.Volume.ToString(CultureInfo.InvariantCulture));
        if (current.Muted != previous?.Muted)
            yield return ("mute", YesNo(current.Muted));
        if (current.Speed != previous?.Speed)
            yield return ("speed", current.Speed.ToString(CultureInfo.InvariantCulture));
        if (current.LoopFile != previous?.LoopFile)
            yield return ("loop-file", current.LoopFile ? "inf" : "no");
        if (current.Deband != previous?.Deband)
            yield return ("deband", YesNo(current.Deband));
        if (current.Interpolation != previous?.Interpolation)
            yield return ("interpolation", YesNo(current.Interpolation));
        if (current.Scale != previous?.Scale)
            yield return ("scale", current.Scale);
        if (current.ToneMapping != (previous?.ToneMapping ?? "auto"))
            yield return ("tone-mapping", current.ToneMapping);
        if (current.VideoSync != previous?.VideoSync)
            yield return ("video-sync", current.VideoSync);
        if (current.AudioPitchCorrection != previous?.AudioPitchCorrection)
            yield return ("audio-pitch-correction", YesNo(current.AudioPitchCorrection));

        static string YesNo(bool value) => value ? "yes" : "no";
    }

    private void ApplyPlaybackProperty(string name, string value)
    {
        try { Client.SetProperty(name, value); }
        catch (MpvException ex) when (ex.ErrorCode is MpvError.PropertyUnavailable or MpvError.PropertyNotFound)
        {
            // Some options are unavailable on the current output driver.
        }
    }
}
