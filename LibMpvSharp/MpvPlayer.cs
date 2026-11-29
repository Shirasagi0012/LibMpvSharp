using LibMpv.Interop;

namespace LibMpvSharp;

/// <summary>Owns one native playback core, its client connections, stream protocols and render context.</summary>
public sealed partial class MpvPlayer : IDisposable, IAsyncDisposable
{
    private readonly Lock _lifecycleLock = new();
    private readonly HashSet<MpvClient> _clients = [];
    private readonly SafeMpvHandle _handle;
    private Task? _closeTask;

    private MpvPlayer(SafeMpvHandle handle)
    {
        _handle = handle;
        // Only the player can order endpoint, graphics and core destruction correctly.
        GC.SuppressFinalize(handle);
    }

    /// <summary>Creates an initialized player, applying the optional startup configuration before initialization.</summary>
    public static unsafe MpvPlayer Create(Action<MpvPlayerConfiguration>? configure = null)
    {
        mpv_handle* raw = NativeMethods.mpv_create();
        if (raw is null)
            throw new InvalidOperationException("mpv_create returned null. Verify native libmpv initialization and LC_NUMERIC.");

        var handle = new SafeMpvHandle(raw, terminateOnDestroy: true);
        try
        {
            foreach (MpvEventId id in Enum.GetValues<MpvEventId>())
            {
                if (id is not (MpvEventId.None or MpvEventId.Shutdown))
                    NativeMethods.mpv_request_event(raw, (mpv_event_id)id, 0);
            }
            configure?.Invoke(new MpvPlayerConfiguration(raw));
            MpvException.ThrowIfFailed(NativeMethods.mpv_initialize(raw), nameof(NativeMethods.mpv_initialize));
            return new MpvPlayer(handle);
        }
        catch
        {
            handle.Dispose();
            handle.Released.GetAwaiter().GetResult();
            throw;
        }
    }

    public bool IsDisposed => Volatile.Read(ref _closeTask) is not null;

    /// <summary>Opens an independent event and command connection to this player.</summary>
    public unsafe MpvClient CreateClient(string? name = null, MpvClientOptions? options = null)
    {
        options ??= new MpvClientOptions();
        options.Validate();
        if (name is not null)
            ArgumentException.ThrowIfNullOrEmpty(name);

        MpvClient client;
        lock (_lifecycleLock)
        {
            ThrowIfDisposed();
            using SafeMpvHandle.Lease control = _handle.Acquire();
            mpv_handle* pointer;
            if (name is null)
                pointer = NativeMethods.mpv_create_client(control.Pointer, null);
            else
            {
                using var nameBuffer = new MpvMarshaling.Utf8CString(name, stackalloc byte[128]);
                fixed (byte* namePointer = nameBuffer.Span)
                    pointer = NativeMethods.mpv_create_client(control.Pointer, (sbyte*)namePointer);
            }
            if (pointer is null)
                throw new InvalidOperationException("libmpv could not create a client connection.");

            var handle = new SafeMpvHandle(pointer, terminateOnDestroy: false);
            try
            {
                client = new MpvClient(this, handle, options);
                _clients.Add(client);
                GC.SuppressFinalize(handle);
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        try
        {
            client.Start();
            ThrowIfDisposed();
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(IsDisposed, this);

    internal void ClientClosed(MpvClient client)
    {
        lock (_lifecycleLock)
            _clients.Remove(client);
    }

    /// <summary>Closes all connections and waits for native player shutdown. Release the active render context first.</summary>
    public void Dispose()
    {
        if (MpvClient.IsDispatchingFor(this))
            throw new InvalidOperationException("Use DisposeAsync from a client event handler and return to the event pump.");
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public ValueTask DisposeAsync() => new(BeginClose(finalizing: false));

    ~MpvPlayer()
    {
        if (_handle is not null)
            ThreadPool.UnsafeQueueUserWorkItem(static player => _ = player.BeginClose(finalizing: true), this, preferLocal: false);
    }

    private Task BeginClose(bool finalizing)
    {
        lock (_lifecycleLock)
        {
            if (_closeTask is not null)
                return _closeTask;

            if (!finalizing)
                ThrowIfRenderContextActive();
            // An abandoned render context may require a GL context unavailable to the finalizer.
            bool releaseCore = !_hasRenderContext;

            MpvClient[] clients = [.. _clients];
            _closeTask = Task.Run(() => CloseCoreAsync(clients, releaseCore));
            GC.SuppressFinalize(this);
            return _closeTask;
        }
    }

    private async Task CloseCoreAsync(MpvClient[] clients, bool releaseCore)
    {
        await Task.WhenAll(clients.Select(client => client.DisposeAsync().AsTask())).ConfigureAwait(false);
        if (releaseCore)
        {
            _handle.Dispose();
            await _handle.Released.ConfigureAwait(false);
            ReleaseStreamRegistrations();
        }
    }
}
