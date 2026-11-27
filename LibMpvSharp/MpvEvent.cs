namespace LibMpvSharp;

public interface IMpvEventDispatcher
{
    bool TryPost(Action callback);
}

public sealed class SynchronizationContextMpvEventDispatcher(SynchronizationContext ctx) : IMpvEventDispatcher
{
    public bool TryPost(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        
        try
        {
            ctx.Post(static state => ((Action)state!)(), callback);
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}

public sealed class ThreadPoolMpvEventDispatcher : IMpvEventDispatcher
{
    public static ThreadPoolMpvEventDispatcher Shared { get; } = new();

    public bool TryPost(Action callback) =>
        ThreadPool.UnsafeQueueUserWorkItem(static cb => cb(), callback, preferLocal: false);
}

public interface IMpvEventPump
{
}
