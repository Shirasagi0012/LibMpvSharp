namespace LibMpvSharp.Tests;

public sealed class EventDispatcherTests
{
    [Fact]
    public void SynchronizationContextDispatcher_PostsAsynchronouslyAndHandlesClosedContext()
    {
        var context = new RecordingSynchronizationContext();
        var dispatcher = new SynchronizationContextMpvEventDispatcher(context);

        bool invoked = false;
        Assert.True(dispatcher.TryPost(() => invoked = true));
        Assert.False(invoked);

        context.RunAll();
        Assert.True(invoked);

        context.ThrowOnPost = new ObjectDisposedException("ctx");
        Assert.False(dispatcher.TryPost(() => { }));

        context.ThrowOnPost = new InvalidOperationException("shutting down");
        Assert.False(dispatcher.TryPost(() => { }));
    }

    [Fact]
    public async Task ThreadPoolDispatcher_ExecutesCallbackOnThreadPool()
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Assert.True(ThreadPoolMpvEventDispatcher.Shared.TryPost(() => completed.SetResult()));

        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private sealed class RecordingSynchronizationContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public Exception? ThrowOnPost { get; set; }

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (ThrowOnPost is not null)
                throw ThrowOnPost;

            _queue.Enqueue((d, state));
        }

        public void RunAll()
        {
            while (_queue.Count > 0)
            {
                var (callback, state) = _queue.Dequeue();
                callback(state);
            }
        }
    }
}
