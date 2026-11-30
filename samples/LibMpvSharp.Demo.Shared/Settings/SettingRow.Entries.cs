using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LibMpvSharp.Demo.Shared.Settings;

public sealed partial class SettingRow
{
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EditLabel))] public partial IReadOnlyList<string> Entries { get; private set; } = [];
    [ObservableProperty] public partial int EntryIndex { get; set; } = -1;
    [ObservableProperty] public partial string EntryName { get; set; } = "";
    [ObservableProperty] public partial string EntryValue { get; set; } = "";
    [ObservableProperty] public partial string EntryLabel { get; set; } = "";
    [ObservableProperty] public partial bool EntryEnabled { get; set; } = true;
    public bool HasEntry => EntryIndex >= 0 && EntryIndex < Entries.Count;

    private void SyncEntries()
    {
        var items = OptionText.Lines(Draft);
        if (Entries.SequenceEqual(items)) return;
        Entries = items;
        if (EntryIndex >= items.Length) EntryIndex = -1;
    }

    private void ClearEntry()
    {
        EntryName = EntryValue = EntryLabel = "";
        EntryEnabled = true;
    }

    partial void OnEntryIndexChanged(int value)
    {
        OnPropertyChanged(nameof(HasEntry));
        ClearEntry();
        if (!HasEntry) return;
        string item = Entries[value];
        if (IsStrings) { EntryValue = item; return; }
        if (IsObjects)
        {
            if (item.StartsWith('@') && item.IndexOf(':') is > 0 and var colon)
            {
                EntryLabel = item[1..colon];
                item = item[(colon + 1)..];
            }
            EntryEnabled = !item.StartsWith('!');
            if (!EntryEnabled) item = item[1..];
        }
        int equals = item.IndexOf('=');
        EntryName = equals < 0 ? item : item[..equals];
        EntryValue = equals < 0 ? "" : item[(equals + 1)..];
    }

    [RelayCommand] private void AddEntry() => StoreEntry(replace: false);
    [RelayCommand] private void ReplaceEntry() => StoreEntry(replace: true);

    private void StoreEntry(bool replace)
    {
        if (replace && !HasEntry) return;
        if (IsPairs && (EntryName.Length == 0 || EntryName.Contains('=')))
        {
            Feedback = "Enter a key without an equals sign.";
            return;
        }
        string item = IsStrings ? EntryValue : IsPairs ? $"{EntryName}={EntryValue}" :
            (EntryLabel.Length > 0 ? $"@{EntryLabel}:" : "") + (EntryEnabled ? "" : "!") + EntryName +
            (EntryValue.Length > 0 ? "=" + EntryValue : "");
        var items = Entries.ToList();
        int index = replace ? EntryIndex : items.Count;
        if (replace) items[index] = item;
        else items.Add(item);
        SetEntries(items, index);
    }

    [RelayCommand]
    private void RemoveEntry()
    {
        if (!HasEntry) return;
        var items = Entries.ToList();
        int index = EntryIndex;
        items.RemoveAt(index);
        SetEntries(items, Math.Min(index, items.Count - 1));
    }

    [RelayCommand] private void MoveUp() => Move(-1);
    [RelayCommand] private void MoveDown() => Move(1);

    private void Move(int direction)
    {
        int start = EntryIndex, end = start + direction;
        if (!HasEntry || end < 0 || end >= Entries.Count) return;
        var items = Entries.ToList();
        (items[start], items[end]) = (items[end], items[start]);
        SetEntries(items, end);
    }

    private void SetEntries(List<string> items, int index)
    {
        EntryIndex = -1;
        Draft = string.Join('\n', items);
        EntryIndex = index < Entries.Count ? index : -1;
    }
}
