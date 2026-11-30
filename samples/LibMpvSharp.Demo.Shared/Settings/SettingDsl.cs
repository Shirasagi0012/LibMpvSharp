using System.Collections.Immutable;

namespace LibMpvSharp.Demo.Shared.Settings;

public static class SettingDsl
{
    public static SettingSection Section(string id, string title, ImmutableArray<SettingPage> pages, string? icon = null) =>
        new(id, title, new PagedContent(pages), icon);
    public static SettingSection Section(string id, string title, ImmutableArray<PageEntry> entries, string? icon = null) =>
        new(id, title, new DirectContent(entries), icon);
    public static SettingPage Page(string id, string title, ImmutableArray<PageEntry> entries, string? icon = null) =>
        new(id, title, entries, icon);
    public static SettingGroup Group(string title, ImmutableArray<SettingOption> options, string? description = null) =>
        new(title, options, description);

    public static SettingOption<T> Option<T>(string key, string title, Editor<T> editor, Mpv binding) =>
        new(key, title, editor, new MpvBinding<T>(binding));
    public static SettingOption<T> Option<T>(string key, string title, Editor<T> editor, ISettingBinding<T> binding) =>
        new(key, title, editor, binding);

    public static Editor<bool> Toggle() => new(EditorKind.Toggle, EditorCommit.Immediate);
    public static Editor<long> Integer(string? unit = null, long? min = null, long? max = null) =>
        new(EditorKind.Integer, EditorCommit.Confirm) { Unit = unit, Minimum = min, Maximum = max };
    public static Editor<double> Number(string? unit = null) => new(EditorKind.Number, EditorCommit.Confirm) { Unit = unit };
    public static Editor<double> Slider(double min, double max, double step = 1, string? unit = null) =>
        new(EditorKind.Slider, EditorCommit.EndOfEdit) { Minimum = min, Maximum = max, Step = step, Unit = unit };
    public static Editor<double> SliderWithNumber(string unit, string maxFrom, double min = 0, double step = 1) =>
        new(EditorKind.SliderWithNumber, EditorCommit.EndOfEdit)
        { Unit = unit, Minimum = min, MaximumFrom = maxFrom, Step = step };
    // Without explicit entries the choices come from option-info/<key>/choices, when available.
    public static Editor<string> Choice(params ImmutableArray<string> choices) =>
        new(EditorKind.Choice, EditorCommit.Immediate) { Choices = choices };
    public static Editor<string> Text() => new(EditorKind.Text, EditorCommit.Confirm);
    public static Editor<string> Color() => new(EditorKind.Color, EditorCommit.Confirm);
    public static Editor<string> FilePicker() => new(EditorKind.File, EditorCommit.Confirm);
    public static Editor<string> FolderPicker() => new(EditorKind.Folder, EditorCommit.Confirm);
    public static Editor<ImmutableArray<string>> OrderedList(char? separator = null) =>
        new(EditorKind.OrderedList, EditorCommit.EndOfEdit) { ListSeparator = separator };
    public static Editor<ImmutableArray<string>> FileList() => new(EditorKind.FileList, EditorCommit.EndOfEdit);
    public static Editor<ImmutableArray<KeyValueEntry>> KeyValues() => new(EditorKind.KeyValues, EditorCommit.EndOfEdit);
    public static Editor<ImmutableArray<ObjectEntry>> FilterChain() => new(EditorKind.FilterChain, EditorCommit.EndOfEdit);
    public static Editor<ImmutableArray<ObjectEntry>> ObjectList() => new(EditorKind.ObjectList, EditorCommit.EndOfEdit);
    public static Editor<string> Expression() => new(EditorKind.Expression, EditorCommit.Confirm);
    public static Editor<string> Time() => new(EditorKind.Time, EditorCommit.Confirm);
    public static Editor<string> Size() => new(EditorKind.Size, EditorCommit.Confirm);
    public static Editor<string> FormatValue(string syntax) =>
        new(EditorKind.FormattedValue, EditorCommit.Confirm) { Syntax = syntax };
    public static Editor<string> ActionEditor() => new(EditorKind.Action, EditorCommit.Confirm);
    public static Editor<string> DevicePicker(string property) =>
        new(EditorKind.Device, EditorCommit.Confirm) { ChoicesProperty = property };
}
