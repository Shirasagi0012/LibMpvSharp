using Avalonia.Controls.Templates;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using LibMpvSharp.Demo.Shared.Settings;

namespace LibMpvSharp.Demo.Avalonia;

public partial class SettingRowView : UserControl
{
    private SettingRow? _row;

    public SettingRowView()
    {
        InitializeComponent();
        ValueSlider.AddHandler(PointerReleasedEvent, (_, _) => _row?.EndSliderEdit(), RoutingStrategies.Bubble, handledEventsToo: true);
        ValueSlider.KeyUp += (_, _) => _row?.EndSliderEdit();
        Loaded += (_, _) => Bind(DataContext as SettingRow);
        Unloaded += (_, _) => Bind(null);
        DataContextChanged += (_, _) => { if (IsLoaded) Bind(DataContext as SettingRow); };
    }

    private void Bind(SettingRow? next)
    {
        if (_row == next) return;
        if (_row != null)
        {
            _row.PropertyChanged -= RowChanged;
            _row.Deactivate();
        }
        _row = next;
        _row?.Activate();
        if (_row != null) _row.PropertyChanged += RowChanged;
        UpdateEditor();
    }

    private void RowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingRow.EditorOpen)) UpdateEditor();
    }

    private void UpdateEditor()
    {
        ExtraEditor.Content = null;
        ExtraEditor.ContentTemplate = null;
        if (_row is not { EditorOpen: true } row) return;
        string key = row.IsCollection ? "CollectionEditor" : "ColorEditor";
        ExtraEditor.ContentTemplate = (IDataTemplate)Resources[key]!;
        ExtraEditor.Content = row;
    }

    private async void CopyKey(object? sender, RoutedEventArgs e)
    {
        if (_row is { } row && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(row.Option.Key);
    }

    private async void Browse(object? sender, RoutedEventArgs e)
    {
        if (_row is not { } row) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        IReadOnlyList<IStorageItem> items;
        if (row.PickFolder) items = await storage.OpenFolderPickerAsync(new());
        else if (row.PickOutput)
        {
            var file = await storage.SaveFilePickerAsync(new());
            items = file == null ? [] : [file];
        }
        else items = await storage.OpenFilePickerAsync(new() { AllowMultiple = row.PickMany });
        try { row.PickPaths(items.Select(i => i.TryGetLocalPath()).OfType<string>()); }
        finally { foreach (var item in items) item.Dispose(); }
    }

    private async void SaveProfile(object? sender, RoutedEventArgs e)
    {
        if (_row is not { } row) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        using var file = await storage.SaveFilePickerAsync(new() { SuggestedFileName = "profile.conf" });
        if (file?.TryGetLocalPath() is { } path) row.WriteProfile(path);
    }
}
