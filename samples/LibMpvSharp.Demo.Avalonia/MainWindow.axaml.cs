using Avalonia;
using LibMpvSharp.Demo.Shared.Settings;
using Avalonia.Interactivity;
using Avalonia.Controls;
using LibMpvSharp.Avalonia;

namespace LibMpvSharp.Demo.Avalonia;

public partial class MainWindow : Window, IPlayerWindowSettings
{
    private bool _detaching;
    private bool _released;

    private SettingsWindow? _settingsWindow;
    public MainWindow()
    {
        InitializeComponent();
        Opened += (_, _) => ((AvaloniaPlayerViewModel)DataContext!).Settings.AttachWindow(this);
    }

    private void OpenSettings(object? sender, RoutedEventArgs e)
    {
        if (_settingsWindow != null) { _settingsWindow.Activate(); return; }
        var player = (AvaloniaPlayerViewModel)DataContext!;
        _settingsWindow = new SettingsWindow { DataContext = new SettingsBrowser(player.Settings) };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show(this);
    }

    async Task IPlayerWindowSettings.RecreateVideoOutputAsync(Action configure)
    {
        var player = VideoView.Player ?? throw new InvalidOperationException("The presenter is detached.");
        await VideoView.DetachAsync();
        try { await Task.Run(configure); }
        finally
        {
            if (IsVisible && !_detaching && !player.IsDisposed)
            {
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                VideoView.Ready += OnReady;
                VideoView.PropertyChanged += OnViewChanged;
                Closed += OnClosed;
                try
                {
                    VideoView.SetCurrentValue(MpvVideoView.PlayerProperty, player);
                    await ready.Task;
                }
                finally
                {
                    VideoView.Ready -= OnReady;
                    VideoView.PropertyChanged -= OnViewChanged;
                    Closed -= OnClosed;
                }

                void OnReady(object? sender, EventArgs args) => ready.TrySetResult();
                void OnClosed(object? sender, EventArgs args) => ready.TrySetCanceled();
                void OnViewChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
                {
                    if (args.Property == MpvVideoView.LastErrorProperty && VideoView.LastError is { } error)
                        ready.TrySetException(error);
                }
            }
        }
    }

    string? IPlayerWindowSettings.Read(string key) => key switch
    {
        "fullscreen" => WindowState == WindowState.FullScreen ? "yes" : "no",
        "window-maximized" => WindowState == WindowState.Maximized ? "yes" : "no",
        "window-minimized" => WindowState == WindowState.Minimized ? "yes" : "no",
        "title-bar" => WindowDecorations == WindowDecorations.Full ? "yes" : "no",
        "border" => WindowDecorations != WindowDecorations.None ? "yes" : "no",
        "ontop" => Topmost ? "yes" : "no",
        "show-in-taskbar" => ShowInTaskbar ? "yes" : "no",
        _ => null
    };

    void IPlayerWindowSettings.Apply(string key, string value)
    {
        bool on = value == "yes";
        switch (key)
        {
            case "fullscreen": WindowState = on ? WindowState.FullScreen : WindowState.Normal; break;
            case "window-maximized": WindowState = on ? WindowState.Maximized : WindowState.Normal; break;
            case "window-minimized": WindowState = on ? WindowState.Minimized : WindowState.Normal; break;
            case "title-bar": WindowDecorations = on ? WindowDecorations.Full : WindowDecorations.BorderOnly; break;
            case "border": WindowDecorations = on ? WindowDecorations.Full : WindowDecorations.None; break;
            case "ontop": Topmost = on; break;
            case "show-in-taskbar": ShowInTaskbar = on; break;
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _released) return;
        e.Cancel = true;
        if (_detaching) return;

        _detaching = true;
        var player = VideoView.Player;
        try
        {
            await VideoView.DetachAsync();
            // Let this closing notification return before requesting the final close.
            await Task.Yield();
            _released = true;
            Close();
            if (IsVisible)
                VideoView.SetCurrentValue(MpvVideoView.PlayerProperty, player);
        }
        catch (OperationCanceledException) when (VideoView.Player != null)
        {
            // A new player was attached while the previous one was detaching.
        }
        catch (Exception) when (VideoView.LastError != null)
        {
            // The view exposes the teardown error. Keep the owning window alive.
        }
        finally
        {
            _released = false;
            _detaching = false;
        }
    }
}
