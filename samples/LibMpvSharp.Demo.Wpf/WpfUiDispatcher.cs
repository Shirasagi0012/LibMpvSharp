using System.Windows.Threading;
using LibMpvSharp.Demo.Shared;

namespace LibMpvSharp.Demo.Wpf;

internal sealed class WpfUiDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public bool CheckAccess() => dispatcher.CheckAccess();

    public void Post(Action action) => dispatcher.BeginInvoke(action);
}
