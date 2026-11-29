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
    public void Invoke(MpvClient client, MpvHookContext context) => _ = InvokeAsync(client, context);

    private async Task InvokeAsync(MpvClient client, MpvHookContext context)
    {
        try
        {
            Task task = handler(context) ?? throw new InvalidOperationException("The asynchronous hook handler returned a null Task.");
            if (!task.IsCompleted)
            {
                await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                // The task's producer may have run our continuation inline while holding a lock.
                await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            }

            if (task.Exception is { } fault)
                client.ReportUnhandledHookException(fault.InnerExceptions.Count == 1 ? fault.InnerExceptions[0] : fault);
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
