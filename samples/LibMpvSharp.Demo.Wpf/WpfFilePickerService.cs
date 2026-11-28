using System.Windows;
using LibMpvSharp.Demo.Shared;
using Microsoft.Win32;

namespace LibMpvSharp.Demo.Wpf;

internal sealed class WpfFilePickerService : IFilePickerService
{
    public Task<string?> PickVideoFileAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult<string?>(null);

        var dialog = new OpenFileDialog
        {
            Title = "Open video",
            Filter = "Video files|*.mp4;*.mkv;*.webm;*.mov;*.avi;*.m4v;*.mpg;*.mpeg;*.ts;*.m2ts;*.wmv;*.flv;*.ogv;*.y4m|All files|*.*"
        };
        return Task.FromResult(dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null);
    }
}
