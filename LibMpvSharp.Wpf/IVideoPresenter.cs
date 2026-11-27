using System.Windows;
using System.Windows.Threading;

namespace LibMpvSharp.Wpf;

internal interface IVideoPresenter : IDisposable
{
    FrameworkElement Visual { get; }
    void Attach();
    void Redraw();
}

internal sealed class RenderDispatcher(Dispatcher dispatcher) : IMpvEventDispatcher
{
    public bool TryPost(Action callback) =>
        dispatcher.BeginInvoke(DispatcherPriority.Render, callback).Status != DispatcherOperationStatus.Aborted;
}
