using LibMpv.Interop;

namespace LibMpvSharp;

public interface IMpvEventDispatcher
{
    /// <summary>
    /// Posts <paramref name="callback"/> to run asynchronously on the target execution context.
    /// Implementations must be thread-safe, non-blocking, and must never invoke <paramref name="callback"/> synchronously inline.
    /// Return <see langword="false"/> if the target dispatcher has shut down.
    /// </summary>
    bool TryPost(Action callback);
}

public sealed class SynchronizationContextMpvEventDispatcher : IMpvEventDispatcher
{
    private readonly SynchronizationContext _context;

    public SynchronizationContextMpvEventDispatcher(SynchronizationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    public bool TryPost(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        try
        {
            _context.Post(static state => ((Action)state!)(), callback);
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

    public bool TryPost(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return ThreadPool.UnsafeQueueUserWorkItem(static work => work(), callback, preferLocal: false);
    }
}

internal interface IMpvRawEventSink
{
    unsafe void OnEvent(mpv_event* rawEvent);
    void OnUnhandledException(Exception exception);
    // Called on the posting thread, possibly inside a native wakeup. Only publish the cause here.
    void RecordPumpFault(Exception exception) { }
    void OnPumpFaulted(Exception exception);
}

internal interface IMpvEventPump : IDisposable
{
    void Start();
    void Stop();
}
