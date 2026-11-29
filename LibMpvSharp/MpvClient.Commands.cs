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

    public Task CommandAsync(ReadOnlySpan<string> args, CancellationToken cancellationToken) =>
        CommandAsyncCore(args, new PendingVoidMpvRequest(), cancellationToken, nameof(CommandAsync));

    public Task<MpvNode> CommandWithResultAsync(params ReadOnlySpan<string> args) =>
        CommandWithResultAsync(args, CancellationToken.None);

    public Task<MpvNode> CommandWithResultAsync(ReadOnlySpan<string> args, CancellationToken cancellationToken) =>
        CommandAsyncCore(args, new PendingCommandResultMpvRequest(), cancellationToken, nameof(CommandWithResultAsync));

    private Task<TResult> CommandAsyncCore<TResult>(
        ReadOnlySpan<string> args,
        PendingMpvRequestBase<TResult> request,
        CancellationToken cancellationToken,
        string operation)
    {
        ThrowIfCannotStartAsyncRequest();

        if (cancellationToken.IsCancellationRequested)
        {
            request.Cancel(cancellationToken);
            return request.Task;
        }

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeUtf8StringArrayScope.Create(args);
        mpv_handle* handle = lease.Pointer;
        sbyte** arguments = argsScope.Pointer;
        return SubmitAsyncRequest(request, id => NativeMethods.mpv_command_async(handle, id, arguments),
            cancellationToken, abortable: true, operation);
    }

    public Task<MpvNode> CommandNodeAsync(MpvNode args, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ThrowIfCannotStartAsyncRequest();

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<MpvNode>(cancellationToken);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var argsScope = MpvMarshaling.NativeMpvNodeScope.Create(args);
        mpv_handle* handle = lease.Pointer;
        mpv_node* arguments = &argsScope.RootNode;
        return SubmitAsyncRequest(new PendingCommandResultMpvRequest(),
            id => NativeMethods.mpv_command_node_async(handle, id, arguments),
            cancellationToken, abortable: true, nameof(CommandNodeAsync));
    }
}
