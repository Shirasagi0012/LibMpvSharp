using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvClient
{
    public void AddHook(string name, Action<MpvHookContext> handler, int priority = 0)
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddHookCore(name, new SyncMpvHookHandler(handler), priority);
    }

    public void AddHook(string name, Func<MpvHookContext, Task> handler, int priority = 0)
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddHookCore(name, new AsyncMpvHookHandler(handler), priority);
    }

    internal void ContinueHook(ulong hookId)
    {
        if (!_handle.TryAcquire(out SafeMpvHandle.Lease lease))
            return;

        using (lease)
        {
            int rc = NativeMethods.mpv_hook_continue(lease.Pointer, hookId);
            if (rc < 0)
                ReportUnhandledException(MpvException.FromErrorCode(rc, nameof(ContinueHook)));
        }
    }

    internal void ReportUnhandledHookException(Exception exception) =>
        ReportUnhandledException(exception);

    private void AddHookCore(string name, IMpvHookHandler handler, int priority)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        ulong id = NextUserData();

        if (!TryRegisterHookHandler(id, handler))
            throw new ObjectDisposedException(nameof(MpvClient));

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[128]);
        int rc;
        fixed (byte* namePtr = nameBuf.Span)
            rc = NativeMethods.mpv_hook_add(lease.Pointer, id, (sbyte*)namePtr, priority);

        if (rc < 0)
        {
            _hookHandlers.TryRemove(id, out _);
            throw MpvException.FromErrorCode(rc, $"AddHook('{name}')");
        }
    }

    private bool TryRegisterHookHandler(ulong id, IMpvHookHandler handler)
    {
        lock (_requestLock)
        {
            if (_requestsClosed)
                return false;

            return _hookHandlers.TryAdd(id, handler);
        }
    }

    private void DispatchHook(mpv_event* rawEvent)
    {
        if (rawEvent->data is null)
            return;

        var hookEvent = (mpv_event_hook*)rawEvent->data;
        string hookName = MpvMarshaling.DecodeUtf8(hookEvent->name);
        var context = new MpvHookContext(this, hookName, hookEvent->id);

        if (_hookHandlers.TryGetValue(rawEvent->reply_userdata, out IMpvHookHandler? handler))
            handler.Invoke(this, context);
        else
            context.Continue();
    }
}
