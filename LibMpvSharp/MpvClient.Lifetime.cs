namespace LibMpvSharp;

public sealed partial class MpvClient
{
    [ThreadStatic]
    private static Stack<MpvClient>? s_callbacks;

    internal static bool IsDispatchingFor(MpvPlayer player) =>
        s_callbacks?.Any(client => ReferenceEquals(client.Player, player)) == true;

    /// <summary>Detaches this client and waits for its native connection to close.</summary>
    public void Dispose()
    {
        if (s_callbacks?.Contains(this) == true)
            throw new InvalidOperationException("Use DisposeAsync from this client's event handler and return to the event pump.");
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public ValueTask DisposeAsync()
    {
        lock (_requestLock)
        {
            if (_closeTask is null)
            {
                TerminateRequests(new ObjectDisposedException(nameof(MpvClient)));
                _closeTask = Task.Run(CloseCoreAsync);
            }
            return new ValueTask(_closeTask);
        }
    }

    private async Task CloseCoreAsync()
    {
        try
        {
            _pump.Dispose();
        }
        finally
        {
            _handle.Dispose();
            await _handle.Released.ConfigureAwait(false);
            _propertyObservers.Clear();
            _hookHandlers.Clear();
            Player.ClientClosed(this);
        }
    }

    private readonly ref struct CallbackScope
    {
        internal CallbackScope(MpvClient client) => (s_callbacks ??= new()).Push(client);
        public void Dispose() => s_callbacks!.Pop();
    }
}
