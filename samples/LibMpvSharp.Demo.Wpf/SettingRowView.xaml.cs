using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using LibMpvSharp.Demo.Shared.Settings;

namespace LibMpvSharp.Demo.Wpf;

public partial class SettingRowView : UserControl
{
    private SettingRow? _row;

    public SettingRowView()
    {
        InitializeComponent();
        ValueSlider.AddHandler(Mouse.MouseUpEvent, new MouseButtonEventHandler((_, _) => _row?.EndSliderEdit()), true);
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
        ExtraEditor.ContentTemplate = (DataTemplate)Resources[key]!;
        ExtraEditor.Content = row;
    }

    private void CopyKey(object sender, RoutedEventArgs e)
    {
        if (_row is { } row) Clipboard.SetText(row.Option.Key);
    }

    private void Browse(object sender, RoutedEventArgs e)
    {
        if (_row is not { } row) return;
        var window = Window.GetWindow(this);
        if (row.PickFolder)
        {
            var dialog = new OpenFolderDialog();
            if (dialog.ShowDialog(window) == true) row.PickPaths([dialog.FolderName]);
        }
        else if (row.PickOutput)
        {
            var dialog = new SaveFileDialog();
            if (dialog.ShowDialog(window) == true) row.PickPaths([dialog.FileName]);
        }
        else
        {
            var dialog = new OpenFileDialog { Multiselect = row.PickMany };
            if (dialog.ShowDialog(window) == true) row.PickPaths(dialog.FileNames);
        }
    }

    private void SaveProfile(object sender, RoutedEventArgs e)
    {
        if (_row is not { } row) return;
        var window = Window.GetWindow(this);
        var dialog = new SaveFileDialog { FileName = "profile.conf", DefaultExt = ".conf" };
        if (dialog.ShowDialog(window) == true) row.WriteProfile(dialog.FileName);
    }
}
