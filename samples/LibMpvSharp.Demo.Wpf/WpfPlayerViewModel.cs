using LibMpvSharp.Demo.Shared;
using LibMpvSharp.Wpf;

namespace LibMpvSharp.Demo.Wpf;

public sealed class WpfPlayerViewModel(IUiDispatcher dispatcher, IFilePickerService filePicker, SettingsStore settings)
    : PlayerViewModel<MpvWpfBackend>(dispatcher, filePicker, settings);
