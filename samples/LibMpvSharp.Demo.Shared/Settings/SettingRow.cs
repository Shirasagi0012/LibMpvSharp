using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LibMpvSharp.Demo.Shared.Settings;

public sealed partial class SettingRow(SettingsSession session, SettingOption option, SettingsBrowser browser) : ObservableObject
{
    private IDisposable? _observation, _boundObservation;
    private bool _active, _loading;
    private string? _draft;
    private OptionState? _state;
    public SettingOption Option { get; } = option;

    [ObservableProperty] public partial string Draft { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowFeedback))] public partial string? Feedback { get; private set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasInspection))] public partial string? Inspection { get; private set; }
    [ObservableProperty] public partial bool DetailsOpen { get; set; }
    [ObservableProperty] public partial bool EditorOpen { get; set; }
    public SettingsBrowser Browser => browser;
    public bool ShowCurrent => !IsProfile && !IsExport && !IsInspection &&
        Option.Target is not (CommandBinding<string> or IMpvOptionBinding { Mode: Mpv.Action });
    public string EditLabel => IsCollection ? $"Edit list ({Entries.Count})" : "Channels";
    public bool IsComplex => IsColor || IsCollection;
    public bool ShowFeedback => !string.IsNullOrEmpty(Feedback);
    public bool IsUnavailable => !Editable && !IsInspection;
    public bool HasInspection => !string.IsNullOrEmpty(Inspection);
    public string? InactiveReason => !Editable && !IsInspection ? Policy : null;

    public string ResetLabel => IsProfile ? "Remove field" : IsExport ? "Remove job option" : "Clear override";
    public string? Help => Option.Help;
    public string? Related => Option.RelatedKeys is { Length: > 0 } keys ? "Related: " + string.Join(", ", keys) : null;
    public string? Conditions => Option.Conditions is { Length: > 0 } conditions
        ? string.Join('\n', conditions.Select(c => $"{c.Condition}  ·  {c.Reason}")) : null;
    public string? Unit => Option.Control.Unit;
    public bool HasUnit => !string.IsNullOrEmpty(Unit);
    public string? Policy => _state?.Policy;
    public string Current => _state?.Current ?? "Unavailable";
    public string? Saved => _state?.Saved is { } value ? "Saved preference: " + value : null;
    public bool Editable => _state?.Editable == true;
    public bool CanReset => _state?.Saved != null || Option.Key is "vo" or "player.video-backend";
    private EditorKind? Kind => Option.Control.Kind;
    public IReadOnlyList<string> Choices => _state?.Choices ?? [];
    public bool IsToggle => Editable && Kind == EditorKind.Toggle;
    public bool IsChoice => Editable && Kind is EditorKind.Choice or EditorKind.Device && Choices.Count > 0;
    public bool IsSlider => Editable && Kind is EditorKind.Slider or EditorKind.SliderWithNumber && _state?.Minimum < _state?.Maximum;
    public bool IsCollection => Editable && Kind is EditorKind.FilterChain or EditorKind.ObjectList or EditorKind.KeyValues or EditorKind.OrderedList or EditorKind.FileList;
    public bool IsList => Kind is EditorKind.FilterChain or EditorKind.ObjectList or EditorKind.KeyValues or EditorKind.OrderedList or EditorKind.FileList ||
        Option.Target is CommandBinding<string>;
    public bool IsColor => Editable && Kind == EditorKind.Color;
    public string PreviewColor => HexColor is { } color ? $"#{color:X8}" : "Transparent";
    private uint? HexColor => Draft.Length is 7 or 9 && Draft[0] == '#' &&
        uint.TryParse(Draft.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
            ? Draft.Length == 7 ? rgb | 0xFF000000 : rgb : null;
    public double Red { get => GetChannel(16); set => SetChannel(16, value); }
    public double Green { get => GetChannel(8); set => SetChannel(8, value); }
    public double Blue { get => GetChannel(0); set => SetChannel(0, value); }
    public double Alpha { get => GetChannel(24); set => SetChannel(24, value); }
    private double GetChannel(int shift) => ((HexColor ?? 0xFF000000) >> shift) & 255;
    private void SetChannel(int shift, double channel)
    {
        if (_loading || !IsColor || !double.IsFinite(channel)) return;
        uint next = (uint)Math.Clamp(Math.Round(channel), 0, 255);
        if (next == GetChannel(shift)) return;
        uint rgba = ((HexColor ?? 0xFF000000) & ~(255u << shift)) | (next << shift);
        Draft = $"#{rgba:X8}";
    }

    public bool IsText => Editable && !IsToggle && !IsCollection && (!IsChoice || Kind == EditorKind.Choice && !Choices.Contains(Draft));
    public bool IsPairs => IsCollection && Kind == EditorKind.KeyValues;
    public bool IsObjects => IsCollection && Kind is EditorKind.ObjectList or EditorKind.FilterChain;
    public bool IsStrings => IsCollection && !IsPairs && !IsObjects;
    public bool CanBrowse => Editable && (Kind is EditorKind.File or EditorKind.Folder or EditorKind.FileList || Option.Key == "playlist");
    public bool PickFolder => Kind == EditorKind.Folder;
    public bool PickMany => Kind == EditorKind.FileList;
    public bool PickOutput => IsExport || Option.Key == "stream-record";
    public bool IsProfile => Option.Target is ProfileFieldBinding<string>;
    public bool CanStartExport => !Browser.ExportRunning && _draft == null;
    public bool IsExport => Option.Target is IMpvOptionBinding { Mode: Mpv.ExportJob };
    public bool IsInspection => Option.Target is IMpvOptionBinding { Mode: Mpv.InspectOnly };
    public bool NeedsApply => Editable && (_draft != null || Option.Target is CommandBinding<string> or IMpvOptionBinding { Mode: Mpv.Action } || IsExport || IsProfile);
    public string ApplyLabel => Option.Target switch
    {
        CommandBinding<string> or IMpvOptionBinding { Mode: Mpv.Action } => "Run",
        IMpvOptionBinding { Mode: Mpv.ExportJob } => "Set job option",
        ProfileFieldBinding<string> => "Set profile field",
        _ => "Apply"
    };
    public string? Hint => Kind switch
    {
        EditorKind.KeyValues => "One key=value pair per line. Order is preserved.",
        EditorKind.FilterChain or EditorKind.ObjectList => "One mpv object per line, e.g. @label:name=parameter=value. Keep a final empty line for automatic fallback.",
        EditorKind.OrderedList or EditorKind.FileList => "One entry per line, in application order.",
        EditorKind.Color => "mpv color, e.g. #RRGGBB or #AARRGGBB.",
        _ => Option.Control.Syntax ?? NumericHint()
    };
    private string? NumericHint()
    {
        if (Kind is not (EditorKind.Integer or EditorKind.Number or EditorKind.Slider or EditorKind.SliderWithNumber)) return null;
        return string.Join("   ", new[] { Option.Control.Unit, _state?.Minimum is { } min ? $"Min {min:g}" : null,
            _state?.Maximum is { } max ? $"Max {max:g}" : null }.Where(s => s != null));
    }
    public double Minimum => _state?.Minimum ?? 0;
    public double Maximum => _state?.Maximum ?? 100;
    public double Step => Option.Control.Step ?? 1;
    public double SliderValue
    {
        get => double.TryParse(Draft, CultureInfo.InvariantCulture, out var result) ? Math.Clamp(result, Minimum, Math.Max(Minimum, Maximum)) : Minimum;
        set { if (!_loading && IsSlider && Math.Abs(value - SliderValue) > 1e-9) Draft = value.ToString("G12", CultureInfo.InvariantCulture); }
    }
    public string? PickedChoice
    {
        get => Choices.Contains(Draft) ? Draft : null;
        set { if (!_loading && value != null && value != Draft) EditChoice(value); }
    }
    public bool ToggleValue
    {
        get => Draft == "yes";
        set { if (!_loading && IsToggle && value != ToggleValue) EditChoice(value ? "yes" : "no"); }
    }

    private void EditChoice(string value)
    {
        Draft = value;
        if (Option.Control.Commit == EditorCommit.Immediate && !IsExport && !IsProfile) Commit();
    }

    partial void OnDraftChanged(string value)
    {
        if (_loading) return;
        _draft = value;
        OnPropertyChanged(nameof(NeedsApply));
        OnPropertyChanged(nameof(CanStartExport));
        if (IsCollection) SyncEntries();
        if (IsColor) foreach (var property in ColorProperties) OnPropertyChanged(property);
        OnPropertyChanged(nameof(SliderValue));
    }

    // Only realized rows subscribe to native changes. The browser retains each draft while its
    // control is recycled, its group is collapsed, or a different page is open.
    public void Activate()
    {
        if (_active) return;
        _active = true;
        Refresh();
        _observation = session.Observe(Option, Refresh);
        string? dependency = Option.Control.ChoicesProperty;
        if (Option.Control.MaximumFrom is { } bound) dependency = "options/" + bound;
        if (dependency != null) _boundObservation = session.ObserveProperty(dependency, Refresh);
        session.Changed += SessionChanged;
        browser.PropertyChanged += BrowserChanged;
    }

    public void Deactivate()
    {
        if (!_active) return;
        _active = false;
        _observation?.Dispose();
        _boundObservation?.Dispose();
        session.Changed -= SessionChanged;
        browser.PropertyChanged -= BrowserChanged;
    }

    private void BrowserChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(browser.ExportRunning)) OnPropertyChanged(nameof(CanStartExport));
    }

    private void SessionChanged(string key)
    {
        if (key == Option.Key || key == Option.Control.MaximumFrom) Refresh();
    }

    private void Refresh()
    {
        if (!_active) return;
        _loading = true;
        try
        {
            _state = session.Read(Option);
            var useLiveValue = !IsCollection && Option.Target is IMpvOptionBinding { Mode: Mpv.Live or Mpv.HostManaged or Mpv.RecreateOutput };
            var initial = useLiveValue ? _state?.Current ?? _state?.Saved : _state?.Saved ?? _state?.Current;
            if (Kind is EditorKind.Number or EditorKind.Slider or EditorKind.SliderWithNumber &&
                decimal.TryParse(initial, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                initial = number.ToString("G29", CultureInfo.InvariantCulture);
            Draft = _draft ?? initial ?? "";
            if (IsCollection) SyncEntries();
            if (_draft == null) Feedback = _state?.Message;
            foreach (string property in EditorProperties) OnPropertyChanged(property);
        }
        finally { _loading = false; }
    }

    private static readonly string[] ColorProperties = [nameof(PreviewColor), nameof(Red), nameof(Green), nameof(Blue), nameof(Alpha)];
    private static readonly string[] EditorProperties = [.. ColorProperties, nameof(IsColor), nameof(ShowCurrent), nameof(ResetLabel), nameof(EditLabel), nameof(IsComplex), nameof(InactiveReason), nameof(IsUnavailable), nameof(Help), nameof(Related), nameof(Conditions),
        nameof(Policy), nameof(Current), nameof(Saved), nameof(Editable), nameof(CanReset), nameof(Choices), nameof(IsToggle),
        nameof(IsCollection), nameof(IsPairs), nameof(IsObjects), nameof(IsStrings), nameof(IsChoice), nameof(IsSlider), nameof(IsText), nameof(IsList), nameof(CanBrowse), nameof(IsProfile), nameof(IsExport),
        nameof(IsInspection), nameof(CanStartExport), nameof(NeedsApply), nameof(ApplyLabel), nameof(Hint), nameof(Minimum), nameof(Maximum), nameof(Step),
        nameof(SliderValue), nameof(PickedChoice), nameof(ToggleValue)];

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (_loading) return;
        string value = Draft;
        try
        {
            await session.ApplyAsync(Option, value);
            if (_draft == value) _draft = null;
            Refresh();
        }
        catch (Exception ex) { Feedback = ex.Message; }
    }

    private void Commit()
    {
        if (ApplyCommand.CanExecute(null)) ApplyCommand.Execute(null);
    }

    public void EndSliderEdit()
    {
        if (IsSlider && _draft != null) Commit();
    }

    [RelayCommand]
    private void Reset()
    {
        _draft = null;
        session.Reset(Option);
        Refresh();
    }

    [RelayCommand]
    private void Inspect()
    {
        Inspection = session.Inspect(Option.Key);
    }

    public void PickPaths(IEnumerable<string> paths)
    {
        var selected = string.Join('\n', paths);
        if (selected.Length > 0) Draft = PickMany && Draft.Length > 0 ? Draft + "\n" + selected : selected;
    }

    public void WriteProfile(string path)
    {
        try { File.WriteAllText(path, session.ProfileText(browser.ProfileName)); Feedback = "Profile saved"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { Feedback = ex.Message; }
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (!CanStartExport) return;
        browser.ExportRunning = true;
        Feedback = "Exporting…";
        try { await session.RunExportAsync(browser.Lifetime); Feedback = "Export completed"; }
        catch (Exception ex) when (ex is MpvException or IOException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException or FormatException)
        { Feedback = ex.Message; }
        finally { browser.ExportRunning = false; }
    }
}
