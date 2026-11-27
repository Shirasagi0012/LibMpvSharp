using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvClient
{
    public void Command(params ReadOnlySpan<string> args)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeUtf8StringArrayScope.Create(args);

        int rc = NativeMethods.mpv_command(lease.Pointer, argsScope.Pointer);
        MpvException.ThrowIfFailed(rc, nameof(Command));
    }

    public void CommandString(string command)
    {
        ArgumentException.ThrowIfNullOrEmpty(command);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var commandBuf = new MpvMarshaling.Utf8CString(command, stackalloc byte[256]);

        fixed (byte* cmdPtr = commandBuf.Span)
        {
            int rc = NativeMethods.mpv_command_string(lease.Pointer, (sbyte*)cmdPtr);
            MpvException.ThrowIfFailed(rc, nameof(CommandString));
        }
    }

    public MpvNode CommandWithResult(params ReadOnlySpan<string> args)
    {
        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeUtf8StringArrayScope.Create(args);
        mpv_node result = default;

        int rc = NativeMethods.mpv_command_ret(lease.Pointer, argsScope.Pointer, &result);
        MpvException.ThrowIfFailed(rc, nameof(CommandWithResult));

        try
        {
            return MpvMarshaling.ReadNode(&result);
        }
        finally
        {
            NativeMethods.mpv_free_node_contents(&result);
        }
    }

    public MpvNode CommandNode(MpvNode args)
    {
        ArgumentNullException.ThrowIfNull(args);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeMpvNodeScope.Create(args);
        mpv_node result = default;

        int rc = NativeMethods.mpv_command_node(lease.Pointer, &argsScope.RootNode, &result);
        MpvException.ThrowIfFailed(rc, nameof(CommandNode));

        try
        {
            return MpvMarshaling.ReadNode(&result);
        }
        finally
        {
            NativeMethods.mpv_free_node_contents(&result);
        }
    }

    public Task CommandAsync(params ReadOnlySpan<string> args) =>
        CommandAsync(args, CancellationToken.None);

    public Task CommandAsync(ReadOnlySpan<string> args, CancellationToken cancellationToken)
    {
        ThrowIfCannotStartAsyncRequest();

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeUtf8StringArrayScope.Create(args);
        var request = new PendingVoidMpvRequest();
        ulong id = NextUserData();

        if (!TryRegisterPendingRequest(id, request))
            throw new ObjectDisposedException(nameof(MpvClient));

        int rc = NativeMethods.mpv_command_async(lease.Pointer, id, argsScope.Pointer);

        if (rc < 0)
        {
            _pendingRequests.TryRemove(id, out _);
            return Task.FromException(MpvException.FromErrorCode(rc, nameof(CommandAsync)));
        }

        request.AttachCancellation(this, id, cancellationToken, abortable: true);
        return request.VoidTask;
    }

    public Task<MpvNode> CommandWithResultAsync(params ReadOnlySpan<string> args) =>
        CommandWithResultAsync(args, CancellationToken.None);

    public Task<MpvNode> CommandWithResultAsync(ReadOnlySpan<string> args, CancellationToken cancellationToken)
    {
        ThrowIfCannotStartAsyncRequest();

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<MpvNode>(cancellationToken);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeUtf8StringArrayScope.Create(args);
        var request = new PendingCommandResultMpvRequest();
        ulong id = NextUserData();

        if (!TryRegisterPendingRequest(id, request))
            throw new ObjectDisposedException(nameof(MpvClient));

        int rc = NativeMethods.mpv_command_async(lease.Pointer, id, argsScope.Pointer);

        if (rc < 0)
        {
            _pendingRequests.TryRemove(id, out _);
            return Task.FromException<MpvNode>(MpvException.FromErrorCode(rc, nameof(CommandWithResultAsync)));
        }

        request.AttachCancellation(this, id, cancellationToken, abortable: true);
        return request.Task;
    }

    public Task<MpvNode> CommandNodeAsync(MpvNode args, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ThrowIfCannotStartAsyncRequest();

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<MpvNode>(cancellationToken);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeMpvNodeScope.Create(args);
        var request = new PendingCommandResultMpvRequest();
        ulong id = NextUserData();

        if (!TryRegisterPendingRequest(id, request))
            throw new ObjectDisposedException(nameof(MpvClient));

        int rc = NativeMethods.mpv_command_node_async(lease.Pointer, id, &argsScope.RootNode);

        if (rc < 0)
        {
            _pendingRequests.TryRemove(id, out _);
            return Task.FromException<MpvNode>(MpvException.FromErrorCode(rc, nameof(CommandNodeAsync)));
        }

        request.AttachCancellation(this, id, cancellationToken, abortable: true);
        return request.Task;
    }
}
