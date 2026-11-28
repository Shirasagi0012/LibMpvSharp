using Avalonia.Controls;
using Avalonia.Platform.Storage;
using LibMpvSharp.Demo.Shared;

namespace LibMpvSharp.Demo.Avalonia;

internal sealed class AvaloniaFilePickerService(TopLevel owner) : IFilePickerService
{
    private static readonly FilePickerFileType Videos = new("Video files")
    {
        Patterns = ["*.mp4", "*.mkv", "*.webm", "*.mov", "*.m4v", "*.avi", "*.mpg", "*.mpeg", "*.ts", "*.y4m"],
        MimeTypes = ["video/*"],
        AppleUniformTypeIdentifiers = ["public.movie"]
    };

    public async Task<string?> PickVideoFileAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested || !owner.StorageProvider.CanOpen)
            return null;

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open video",
            FileTypeFilter = [Videos, FilePickerFileTypes.All]
        });
        using var file = files.FirstOrDefault();
        return cancellationToken.IsCancellationRequested ? null : file?.TryGetLocalPath();
    }
}
