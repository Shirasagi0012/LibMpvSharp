using LibMpv.Interop;

namespace LibMpvSharp;

public sealed class MpvHookContext
{
    private readonly MpvClient _client;
    private int _continued;

    internal MpvHookContext(MpvClient client, string name, ulong id)
    {
        _client = client;
        Name = name;
        Id = id;
    }

    public string Name { get; }

    public ulong Id { get; }

    public bool IsContinued => Volatile.Read(ref _continued) != 0;

    /// <summary>
    /// Signals libmpv to resume past this hook. Safe to call multiple times;
    /// subsequent calls are ignored so <c>mpv_hook_continue</c> is invoked at most once.
    /// </summary>
    public void Continue()
    {
        if (Interlocked.Exchange(ref _continued, 1) != 0)
            return;

        _client.ContinueHook(Id);
    }
}

internal interface IMpvHookHandler
{
    void Invoke(MpvClient client, MpvHookContext context);
}

internal sealed class SyncMpvHookHandler(Action<MpvHookContext> handler) : IMpvHookHandler
{
    public void Invoke(MpvClient client, MpvHookContext context)
    {
        try
        {
            handler(context);
        }
        catch (Exception ex)
        {
            client.ReportUnhandledHookException(ex);
        }
        finally
        {
            context.Continue();
        }
    }
}

internal sealed class AsyncMpvHookHandler(Func<MpvHookContext, Task> handler) : IMpvHookHandler
{
    public void Invoke(MpvClient client, MpvHookContext context)
    {
        Task task;
        try
        {
            task = handler(context);
        }
        catch (Exception ex)
        {
            client.ReportUnhandledHookException(ex);
            context.Continue();
            return;
        }

        if (task.IsCompleted)
        {
            CompleteAsyncHook(task, client, context);
            return;
        }

        _ = task.ContinueWith(
            static (completedTask, state) =>
            {
                var (owner, hookContext) = ((MpvClient, MpvHookContext))state!;
                CompleteAsyncHook(completedTask, owner, hookContext);
            },
            (client, context),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static void CompleteAsyncHook(Task completedTask, MpvClient client, MpvHookContext context)
    {
        if (completedTask.IsFaulted && completedTask.Exception is not null)
        {
            Exception error = completedTask.Exception.InnerExceptions.Count == 1
                ? completedTask.Exception.InnerExceptions[0]
                : completedTask.Exception;
            client.ReportUnhandledHookException(error);
        }

        context.Continue();
    }
}
