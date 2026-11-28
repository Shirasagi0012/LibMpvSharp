using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using LibMpvSharp.Demo.Shared;

namespace LibMpvSharp.Demo.Avalonia;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var settingsPath = Environment.GetEnvironmentVariable("LIBMPVSHARP_DEMO_SETTINGS");
            var store = new SettingsStore(string.IsNullOrWhiteSpace(settingsPath)
                ? SettingsStore.GetDefaultPath("avalonia") : settingsPath);
            var player = new AvaloniaPlayerViewModel(new AvaloniaUiDispatcher(), new AvaloniaFilePickerService(window), store);
            if (desktop.Args is [var path, ..])
                player.LoadFile(path);

            window.DataContext = player;
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => player.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
