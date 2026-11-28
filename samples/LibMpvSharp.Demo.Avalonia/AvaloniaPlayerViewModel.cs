using LibMpvSharp.Avalonia;
using LibMpvSharp.Demo.Shared;

namespace LibMpvSharp.Demo.Avalonia;

public sealed class AvaloniaPlayerViewModel(IUiDispatcher dispatcher, IFilePickerService filePicker, SettingsStore store)
    : PlayerViewModel<MpvAvaloniaBackend>(dispatcher, filePicker, store);
