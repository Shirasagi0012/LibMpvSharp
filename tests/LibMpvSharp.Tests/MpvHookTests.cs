using System.Collections.Concurrent;

namespace LibMpvSharp.Tests;

public sealed class MpvHookTests
{
    [Fact]
    public async Task AsyncHooks_ReportHandlerFailuresAndAlwaysContinue()
    {
        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient();
        var failures = new ConcurrentQueue<Exception>();
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var invoked = new TaskCompletionSource<MpvHookContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.UnhandledEventException += (_, e) => failures.Enqueue(e.Exception);
        client.FileLoaded += (_, _) => loaded.TrySetResult();

        var synchronousFailure = new OperationCanceledException();
        var firstFailure = new FormatException();
        var secondFailure = new IOException();
        client.AddHook("on_load", hook =>
        {
            invoked.SetResult(hook);
            return null!;
        }, priority: 0);
        Func<MpvHookContext, Task> throwsSynchronously = _ => throw synchronousFailure;
        client.AddHook("on_load", throwsSynchronously, priority: 1);
        client.AddHook("on_load", _ => Task.FromCanceled(new CancellationToken(canceled: true)), priority: 2);
        client.AddHook("on_load", _ => Task.WhenAll(Task.FromException(firstFailure), Task.FromException(secondFailure)), priority: 3);
        client.AddHook("on_load", hook =>
        {
            hook.Continue();
            return Task.CompletedTask;
        }, priority: 4);

        try
        {
            await client.CommandAsync("loadfile", "av://lavfi:color=c=blue:s=16x16:d=1").WaitAsync(TimeSpan.FromSeconds(5));
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            if (invoked.Task.IsCompletedSuccessfully)
                (await invoked.Task).Continue();
        }

        Assert.Collection(failures,
            error => Assert.IsType<InvalidOperationException>(error),
            error => Assert.Same(synchronousFailure, error),
            error => Assert.Collection(Assert.IsType<AggregateException>(error).InnerExceptions,
                first => Assert.Same(firstFailure, first),
                second => Assert.Same(secondFailure, second)));
    }

    [Fact]
    public async Task AsyncHook_DoesNotReportAnIncompleteTaskFailureInlineWithItsProducer()
    {
        await using MpvPlayer player = TestPlayer.Create();
        await using MpvClient client = player.CreateClient();
        var producerLock = new object();
        var pending = new TaskCompletionSource();
        var hookDispatched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reportedInline = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.FileLoaded += (_, _) => loaded.TrySetResult();
        client.UnhandledEventException += (_, _) => reportedInline.TrySetResult(Monitor.IsEntered(producerLock));
        client.EventReceived += (_, e) =>
        {
            if (e.EventId == MpvEventId.Hook)
                hookDispatched.TrySetResult();
        };
        client.AddHook("on_load", _ => pending.Task);

        try
        {
            await client.CommandAsync("loadfile", "av://lavfi:color=c=blue:s=16x16:d=1").WaitAsync(TimeSpan.FromSeconds(5));
            await hookDispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await Task.Run(() =>
            {
                lock (producerLock)
                    pending.SetException(new InvalidOperationException());
            });
            Assert.False(await reportedInline.Task.WaitAsync(TimeSpan.FromSeconds(5)));
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            pending.TrySetResult();
        }
    }

    [Fact]
    public void AddHook_RejectsAnEmbeddedNull()
    {
        using MpvPlayer player = TestPlayer.Create();
        using MpvClient client = player.CreateClient();
        Assert.Throws<ArgumentException>(() => client.AddHook("on_load\0suffix", _ => { }));
    }
}
