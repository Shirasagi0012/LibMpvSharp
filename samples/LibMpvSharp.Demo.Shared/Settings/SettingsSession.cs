using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;

namespace LibMpvSharp.Demo.Shared.Settings;

public interface IPlayerWindowSettings
{
    string? Read(string key);
    void Apply(string key, string value);
    Task RecreateVideoOutputAsync(Action configure);
}

public sealed record OptionState(string? Current, string? Saved, IReadOnlyList<string> Choices,
    double? Minimum, double? Maximum, bool Editable, string Policy, string? Message);

public sealed class SettingsSession
{
    private readonly MpvClient _client;
    private readonly Action<PlayerSettings> _save;
    private readonly Dictionary<string, string> _baseline = [];
    private readonly ConcurrentDictionary<string, string> _messages;
    private readonly Dictionary<string, string> _job = [];
    private readonly Dictionary<string, string> _profile = [];
    private readonly IReadOnlyList<string> _backends;
    private volatile PlayerSettings _settings;
    private IPlayerWindowSettings? _window;

    public PlayerSettings Preferences => _settings;
    public event Action<string>? Changed;

    internal SettingsSession(MpvClient client, PlayerSettings settings, Action<PlayerSettings> save,
        IReadOnlyList<string> backends, ConcurrentDictionary<string, string> messages)
    {
        _client = client;
        _settings = settings;
        _save = save;
        _backends = backends;
        _messages = messages;
        foreach (var (key, value) in settings.Mpv.OrderBy(x => x.Key == "volume" ? 1 : 0))
        {
            if (!PlayerSettingsCatalog.Catalog.ByKey.TryGetValue(key, out var loc)) continue;
            if (Mode(loc.Option) is not (Mpv.Live or Mpv.RecreateOutput) && key != "vid") continue;
            if (RestartOutput(loc.Option)) continue;
            try { WriteLive(loc.Option, value); }
            catch (Exception ex) when (ex is MpvException or FormatException) { _messages[key] = ex.Message; }
        }
        _client.AddHook("on_load", _ =>
        {
            foreach (var (key, value) in _settings.Mpv)
            {
                if (!PlayerSettingsCatalog.Catalog.ByKey.TryGetValue(key, out var loc) || Mode(loc.Option) != Mpv.OnNextFile)
                    continue;
                try
                {
                    OptionText.Set(_client, "file-local-options/" + key, loc.Option, value);
                    _messages.TryRemove(key, out var ignored);
                }
                catch (Exception ex) when (ex is MpvException or FormatException) { _messages[key] = ex.Message; }
            }
        });
    }

    internal static void Configure(MpvPlayerConfiguration config, PlayerSettings settings, ConcurrentDictionary<string, string> errors)
    {
        foreach (var (key, value) in settings.Mpv)
        {
            if (!PlayerSettingsCatalog.Catalog.ByKey.TryGetValue(key, out var loc) ||
                !RequiresStartup(loc.Option)) continue;
            try { OptionText.Set(config, loc.Option, value); }
            catch (Exception ex) when (ex is MpvException or FormatException) { errors[key] = ex.Message; }
        }
    }

    internal static bool RequiresStartup(SettingOption option) => Mode(option) == Mpv.BeforeInit || RestartOutput(option);

    // GPU context creation belongs to the presenter. Configure it before the next attachment at startup.
    private static bool RestartOutput(SettingOption option) => Mode(option) == Mpv.RecreateOutput &&
        PlayerSettingsCatalog.Catalog.ByKey[option.Key].Section.Id == "video";

    private static bool TemporaryOffset(string key) => key is "osd-margin-y-offset" or "sub-margin-y-offset";

    private static Mpv? Mode(SettingOption option) => (option.Target as IMpvOptionBinding)?.Mode;

    public void AttachWindow(IPlayerWindowSettings window)
    {
        _window = window;
        foreach (var (key, value) in _settings.Host.Window)
            if (window.Read(key) != null) window.Apply(key, value);
    }

    internal void SetHost(HostSettings host)
    {
        if (_settings.Host == host) return;
        Save(_settings with { Host = host });
    }

    private void Save(PlayerSettings settings)
    {
        _settings = settings;
        _save(settings);
    }

    public OptionState Read(SettingOption option)
    {
        var key = option.Key;
        var mode = Mode(option);
        var editor = option.Control;
        string? saved = _settings.Mpv.GetValueOrDefault(key);
        string? current = null;
        IReadOnlyList<string> choices = editor.Choices;
        double? min = editor.Minimum, max = editor.Maximum;
        bool editable = true;
        string policy = mode switch
        {
            Mpv.OnNextFile => "Applies when the next file opens",
            Mpv.BeforeInit => "Applies after restarting the player",
            Mpv.RecreateOutput when RestartOutput(option) => _window == null ? "Applies after restart" : "Recreates the video output",
            Mpv.RecreateOutput => "Changes the audio output configuration",
            Mpv.Action => "Runs once",
            Mpv.ExportJob => "Used only for this export job",
            Mpv.InspectOnly => "Runtime information",
            _ => "Applies immediately"
        };
        if (key == "player.video-backend") { current = _settings.Host.Backend; choices = _backends; }
        else if (key == "vo")
        {
            current = OptionText.Read(_client, option);
            saved = _settings.Host.NativeVo;
            policy = "Driver list for the NativeWindow presenter";
        }
        else if (TemporaryOffset(key))
        {
            current = OptionText.Read(_client, option);
            editable = current != null;
            policy = "Temporary offset for this playback session";
        }
        else if (mode == Mpv.HostManaged && key != "vid")
        {
            current = _window?.Read(key);
            editable = current != null;
            saved = _settings.Host.Window.GetValueOrDefault(key);
            policy = editable ? "Changes the player window" : "Managed by the embedded player or platform window system";
        }
        else if (option.Target is ProfileFieldBinding<string> field)
        {
            saved = _profile.GetValueOrDefault(field.Field);
            policy = "Field in the profile being authored";
        }
        else if (option.Target is CommandBinding<string> cmd)
            policy = "Enter one argument per line in this order: " + string.Join(", ", cmd.Arguments);
        else if (mode == Mpv.InspectOnly) { editable = false; }
        else
        {
            try
            {
                var info = _client.TryGetPropertyNode("option-info/" + key, out var n) && n.TryGetMap(out var map) ? map : null;
                editable = info != null || mode == Mpv.Action;
                if (!editable) policy = "Unavailable in this libmpv build";
                if (info != null)
                {
                    if (choices.Count == 0 && info.TryGetValue("choices", out var c) && c.TryGetArray(out var items))
                        choices = items.Select(i => i.ToString()).ToArray();
                    if (info.TryGetValue("min", out var lower)) min ??= Numeric(lower);
                    if (info.TryGetValue("max", out var upper)) max ??= Numeric(upper);
                }
                if (editor.MaximumFrom is { } limit && _client.TryGetPropertyDouble("options/" + limit, out var bound))
                    max = bound;
                if (editor.ChoicesProperty is { } prop && _client.TryGetPropertyNode(prop, out var devices) && devices.TryGetArray(out var list))
                    choices = list.Where(d => d.TryGetMap(out var m) && m.ContainsKey("name")).Select(d => d.AsMap()["name"].ToString()).ToArray();
                if (editable && mode is not (Mpv.Action or Mpv.ExportJob)) current = OptionText.Read(_client, option);
                if (mode == Mpv.ExportJob) saved = _job.GetValueOrDefault(key);
            }
            catch (MpvException ex) { _messages[key] = ex.Message; }
        }
        return new(current, saved, choices, min, max, editable, policy, _messages.GetValueOrDefault(key));
    }

    private static double? Numeric(MpvNode node) => double.TryParse(node.ToString(), CultureInfo.InvariantCulture, out var number) ? number : null;

    private readonly SemaphoreSlim _outputChange = new(1, 1);

    public async Task<string> ApplyAsync(SettingOption option, string value)
    {
        if (!RestartOutput(option) || _window is not { } window) return Apply(option, value);
        await _outputChange.WaitAsync();
        try
        {
            var state = Read(option);
            if (!state.Editable) throw new InvalidOperationException(state.Policy);
            OptionText.Validate(option, value, state.Minimum, state.Maximum);
            string key = option.Key;
            string? previous = state.Current;
            try
            {
                await window.RecreateVideoOutputAsync(() => OptionText.Set(_client, "options/" + key, option, value));
            }
            catch (Exception) when (previous != null && !_client.IsDisposed)
            {
                await window.RecreateVideoOutputAsync(() => OptionText.Set(_client, "options/" + key, option, previous));
                throw;
            }
            Save(_settings with { Mpv = _settings.Mpv.SetItem(key, value) });
            _messages[key] = "Video output recreated";
            Changed?.Invoke(key);
            return _messages[key];
        }
        finally { _outputChange.Release(); }
    }

    public string Apply(SettingOption option, string value)
    {
        var state = Read(option);
        if (!state.Editable) throw new InvalidOperationException(state.Policy);
        OptionText.Validate(option, value, state.Minimum, state.Maximum);
        if (option.Control.Kind == EditorKind.Device && state.Choices.Count > 0 && !state.Choices.Contains(value))
            throw new FormatException("The selected device is no longer available.");
        var mode = Mode(option);
        string key = option.Key;
        string message = "Applied";
        if (key == "player.video-backend")
        {
            if (!_backends.Contains(value)) throw new FormatException("Choose an available presentation backend.");
            SetHost(_settings.Host with { Backend = value });
        }
        else if (key == "vo")
        {
            if (_client.TryGetPropertyNode("option-info/vo/choices", out var drivers) && drivers.TryGetArray(out var names))
            {
                var known = names.Select(n => n.ToString()).ToHashSet(StringComparer.Ordinal);
                var requested = OptionText.Lines(value);
                if (requested.Length > 0 && !requested.Any(entry =>
                {
                    string name = entry.Split('=')[0];
                    int label = name.IndexOf(':');
                    if (name.StartsWith('@') && label > 0) name = name[(label + 1)..];
                    return name.Length == 0 || known.Contains(name.TrimStart('!'));
                })) throw new FormatException("This libmpv build has no matching video output driver.");
            }
            SetHost(_settings.Host with { NativeVo = value });
        }
        else if (TemporaryOffset(key)) OptionText.Set(_client, "options/" + key, option, value);
        else if (mode == Mpv.HostManaged && key != "vid")
        {
            _window!.Apply(key, value);
            var preferences = _settings.Host.Window;
            if (value == "yes" && key is "fullscreen" or "window-minimized" or "window-maximized")
                preferences = preferences.RemoveRange(["fullscreen", "window-minimized", "window-maximized"]);
            SetHost(_settings.Host with { Window = preferences.SetItem(key, value) });
        }
        else if (option.Target is ProfileFieldBinding<string> field) { _profile[field.Field] = value; message = "Added to profile"; }
        else if (option.Target is CommandBinding<string> cmd)
        {
            var args = OptionText.Lines(value);
            if (args.Length != cmd.Arguments.Length) throw new FormatException("Expected " + string.Join(", ", cmd.Arguments) + ".");
            _client.Command([cmd.Command, .. args]);
            message = "Command sent";
        }
        else if (mode == Mpv.Action)
        {
            switch (key)
            {
                case "include": _client.LoadConfigFile(value); break;
                case "playlist": _client.Command("loadlist", value, "replace"); break;
                case "profile":
                    foreach (var profile in OptionText.Lines(value)) _client.Command("apply-profile", profile);
                    break;
                case "stream-record": _client.SetProperty(key, value); break;
                default: throw new InvalidOperationException("Unknown player action.");
            }
            message = "Action completed";
        }
        else if (mode == Mpv.ExportJob) { _job[key] = value; message = "Added to export job"; }
        else
        {
            if (mode is Mpv.BeforeInit or Mpv.OnNextFile || RestartOutput(option)) message = state.Policy;
            else WriteLive(option, value);
            Save(_settings with { Mpv = _settings.Mpv.SetItem(key, value) });
        }
        _messages[key] = message;
        Changed?.Invoke(key);
        return message;
    }

    private void WriteLive(SettingOption option, string value)
    {
        if (!_baseline.ContainsKey(option.Key) && OptionText.Read(_client, option) is { } before)
            _baseline[option.Key] = before;
        OptionText.Set(_client, "options/" + option.Key, option, value);
    }

    public string Reset(SettingOption option)
    {
        var key = option.Key;
        string message = "Preference removed";
        if (option.Target is ProfileFieldBinding<string> field) _profile.Remove(field.Field);
        else if (Mode(option) == Mpv.ExportJob) _job.Remove(key);
        else if (key == "player.video-backend") SetHost(_settings.Host with { Backend = "Auto" });
        else if (key == "vo") SetHost(_settings.Host with { NativeVo = new HostSettings().NativeVo });
        else if (_settings.Host.Window.ContainsKey(key))
        {
            SetHost(_settings.Host with { Window = _settings.Host.Window.Remove(key) });
            message = "Preference removed. Restart to restore the initial window state.";
        }
        else if (_settings.Mpv.ContainsKey(key))
        {
            message = Mode(option) == Mpv.OnNextFile ? "Inherits on the next file" : "Inherits after restart";
            if (_baseline.Remove(key, out var original))
            {
                try { OptionText.Set(_client, "options/" + key, option, original); message = "Restored inherited value"; }
                catch (MpvException) { /* Removing the preference still restores inheritance on restart. */ }
            }
            Save(_settings with { Mpv = _settings.Mpv.Remove(key) });
        }
        _messages[key] = message;
        Changed?.Invoke(key);
        return message;
    }

    public IDisposable? Observe(SettingOption option, Action refresh)
    {
        if (Mode(option) is null or Mpv.Action or Mpv.InspectOnly or Mpv.ExportJob or Mpv.HostManaged) return null;
        return _client.ObservePropertyString("options/" + option.Key, _ => refresh());
    }

    internal IDisposable ObserveProperty(string name, Action refresh) => _client.ObservePropertyString(name, _ => refresh());

    public string Inspect(string key)
    {
        string? prop = key switch
        {
            "version" => "mpv-version", "list-options" => "option-list", "list-properties" => "property-list",
            "list-protocols" => "protocol-list", "input-keylist" => "input-key-list", "input-cmdlist" => "command-list",
            "show-profile" => "profile-list", _ => null
        };
        if (prop == null) return "Command-line only in this embedded player.";
        return _client.TryGetPropertyNode(prop, out var result) ? Describe(result) : "Unavailable in this build.";
    }

    private static string Describe(MpvNode node) => node.TryGetArray(out var arr)
        ? string.Join('\n', arr.Select(Describe)) : node.TryGetMap(out var map)
        ? string.Join(", ", map.Select(p => p.Key + "=" + Describe(p.Value))) : node.ToString();

    public string ProfileText(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(['[', ']', '\r', '\n', '\0']) >= 0)
            throw new FormatException("Enter a profile name without brackets or line breaks.");
        if (_profile.Values.Any(v => v.IndexOfAny(['\r', '\n']) >= 0))
            throw new FormatException("Profile fields must each fit on one line.");
        return $"[{name}]\n" + string.Join('\n', _profile.Select(p =>
            $"{p.Key}=%{System.Text.Encoding.UTF8.GetByteCount(p.Value)}%{p.Value}")) + "\n";
    }

    public Task RunExportAsync(CancellationToken cancellationToken)
    {
        if (!_client.TryGetPropertyString("path", out var source)) throw new InvalidOperationException("Open a media file first.");
        var options = _job.ToArray();
        var outputs = options.Where(p => (p.Key is "o" or "stream-dump" or "ao-pcm-file") && p.Value.Length > 0).ToArray();
        if (outputs.Length != 1) throw new InvalidOperationException("Set one output path for encoding, PCM, or a stream dump.");
        return Task.Run(() => ExportJob.RunAsync(source, outputs[0], options, cancellationToken), cancellationToken);
    }
}
