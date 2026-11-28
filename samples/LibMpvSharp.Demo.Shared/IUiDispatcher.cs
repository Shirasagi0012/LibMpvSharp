namespace LibMpvSharp.Demo.Shared;

public interface IUiDispatcher
{
    bool CheckAccess();

    /// <summary>Queues work on the UI thread and returns without invoking it inline, including from native wakeup callbacks.</summary>
    void Post(Action action);
}
