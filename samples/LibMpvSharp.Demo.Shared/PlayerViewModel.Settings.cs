using System.Globalization;
using LibMpvSharp.Demo.Shared.Settings;

namespace LibMpvSharp.Demo.Shared;

public partial class PlayerViewModel<TBackend>
{
    public static IReadOnlyList<double> SpeedPresets { get; } = [0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 3.0, 4.0];
    public SettingsSession Settings { get; }
    public TBackend SelectedBackend => Enum.TryParse<TBackend>(_settings.Host.Backend, true, out var value) && Enum.IsDefined(value)
        ? value : Enum.TryParse<TBackend>("Auto", out var automatic) ? automatic : default;
    public string NativeVo => _settings.Host.NativeVo.ReplaceLineEndings(",");
    public string? LastFilePath => _settings.Host.LastFilePath;
    public bool ShowStats
    {
        get => _settings.Host.ShowStats;
        set => Settings.SetHost(_settings.Host with { ShowStats = value });
    }

    private double _volume, _speed, _volumeMaximum;
    private bool _muted;
    public double VolumeMaximum => _volumeMaximum;
    public double Volume
    {
        get => _volume;
        set
        {
            if (double.IsFinite(value) && value != _volume)
                SetTransport("volume", Math.Clamp(value, 0, VolumeMaximum).ToString(CultureInfo.InvariantCulture));
        }
    }
    public bool Muted
    {
        get => _muted;
        set { if (value != _muted) SetTransport("mute", value ? "yes" : "no"); }
    }
    public double Speed
    {
        get => _speed;
        set { if (double.IsFinite(value) && value > 0 && value != _speed) SetTransport("speed", value.ToString(CultureInfo.InvariantCulture)); }
    }

    private void SetTransport(string key, string value) => Settings.Apply(PlayerSettingsCatalog.Catalog.ByKey[key].Option, value);

    private void ReadTransport(string key)
    {
        switch (key)
        {
            case "volume-max" when Client.TryGetPropertyDouble(key, out var maximum):
                SetProperty(ref _volumeMaximum, maximum, nameof(VolumeMaximum)); break;
            case "volume" when Client.TryGetPropertyDouble(key, out var volume):
                SetProperty(ref _volume, volume, nameof(Volume)); break;
            case "mute" when Client.TryGetPropertyBool(key, out var muted):
                SetProperty(ref _muted, muted, nameof(Muted)); break;
            case "speed" when Client.TryGetPropertyDouble(key, out var speed):
                if (SetProperty(ref _speed, speed, nameof(Speed))) OnPropertyChanged(nameof(SpeedText));
                break;
        }
    }

    private void SaveSettings(PlayerSettings next)
    {
        var previous = _settings.Host;
        _settings = next;
        _store.ScheduleSave(next);
        if (previous == next.Host) return;
        if (previous.Backend != next.Host.Backend || previous.NativeVo != next.Host.NativeVo && next.Host.Backend == "NativeWindow")
            _viewReady = false;
        if (previous.Backend != next.Host.Backend) OnPropertyChanged(nameof(SelectedBackend));
        if (previous.NativeVo != next.Host.NativeVo) OnPropertyChanged(nameof(NativeVo));
        if (previous.LastFilePath != next.Host.LastFilePath) OnPropertyChanged(nameof(LastFilePath));
        if (previous.ShowStats != next.Host.ShowStats)
        {
            OnPropertyChanged(nameof(ShowStats));
            RefreshStats();
        }
    }
}
