namespace LibMpvSharp.Demo.Shared;

public interface IFilePickerService
{
    Task<string?> PickVideoFileAsync(CancellationToken cancellationToken = default);
}
