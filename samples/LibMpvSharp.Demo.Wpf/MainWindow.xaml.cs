using System.Windows.Threading;
using LibMpvSharp.Wpf;
using LibMpvSharp.Demo.Shared.Settings;
using System.Windows;

namespace LibMpvSharp.Demo.Wpf;

public partial class MainWindow : Window, IPlayerWindowSettings
{
    private SettingsWindow? _settingsWindow;
    public MainWindow()
    {
        InitializeComponent();
        ContentRendered += (_, _) => ((WpfPlayerViewModel)DataContext!).Settings.AttachWindow(this);
    }

    private void OpenSettings(object? sender, RoutedEventArgs e)
    {
        if (_settingsWindow != null) { _settingsWindow.Activate(); return; }
        var player = (WpfPlayerViewModel)DataContext!;
        _settingsWindow = new SettingsWindow { Owner = this, DataContext = new SettingsBrowser(player.Settings) };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    async Task IPlayerWindowSettings.RecreateVideoOutputAsync(Action configure)
    {
        var player = VideoView.Player ?? throw new InvalidOperationException("The presenter is detached.");
        VideoView.SetCurrentValue(MpvVideoView.PlayerProperty, null);
        // The WPF view performs its pending detach/attach at Loaded priority.
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        try { await Task.Run(configure); }
        finally
        {
            if (IsLoaded && !player.IsDisposed)
            {
                VideoView.SetCurrentValue(MpvVideoView.PlayerProperty, player);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                if (VideoView.LastError is { } error) throw new InvalidOperationException("Video output failed to attach.", error);
            }
        }
    }

    string? IPlayerWindowSettings.Read(string key) => key switch
    {
        "fullscreen" => WindowStyle == WindowStyle.None && WindowState == WindowState.Maximized ? "yes" : "no",
        "window-maximized" => WindowState == WindowState.Maximized ? "yes" : "no",
        "window-minimized" => WindowState == WindowState.Minimized ? "yes" : "no",
        "title-bar" => WindowStyle == WindowStyle.None ? "no" : "yes",
        "ontop" => Topmost ? "yes" : "no",
        "show-in-taskbar" => ShowInTaskbar ? "yes" : "no",
        _ => null
    };

    void IPlayerWindowSettings.Apply(string key, string value)
    {
        bool on = value == "yes";
        switch (key)
        {
            case "fullscreen": WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
                WindowState = on ? WindowState.Maximized : WindowState.Normal; break;
            case "window-maximized": WindowState = on ? WindowState.Maximized : WindowState.Normal; break;
            case "window-minimized": WindowState = on ? WindowState.Minimized : WindowState.Normal; break;
            case "title-bar": WindowStyle = on ? WindowStyle.SingleBorderWindow : WindowStyle.None; break;
            case "ontop": Topmost = on; break;
            case "show-in-taskbar": ShowInTaskbar = on; break;
        }
    }
}
