using Avalonia.Threading;
using LibMpvSharp.Demo.Shared;

namespace LibMpvSharp.Demo.Avalonia;

internal sealed class AvaloniaUiDispatcher : IUiDispatcher
{
    public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();
    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
