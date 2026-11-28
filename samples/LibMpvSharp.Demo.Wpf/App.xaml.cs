using System.Windows;
using LibMpvSharp.Demo.Shared;

namespace LibMpvSharp.Demo.Wpf;

public partial class App : Application
{
    private WpfPlayerViewModel? _player;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string settingsPath = SettingsStore.GetDefaultPath("wpf");
        string? mediaPath = null;
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i] == "--settings")
            {
                if (++i < e.Args.Length)
                    settingsPath = e.Args[i];
            }
            else
                mediaPath ??= e.Args[i];
        }

        _player = new WpfPlayerViewModel(new WpfUiDispatcher(Dispatcher), new WpfFilePickerService(),
            new SettingsStore(settingsPath));
        if (mediaPath is not null)
            _player.LoadFile(mediaPath);

        MainWindow = new MainWindow { DataContext = _player };
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _player?.Dispose();
        base.OnExit(e);
    }
}
