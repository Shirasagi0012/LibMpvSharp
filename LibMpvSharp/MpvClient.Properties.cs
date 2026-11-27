using System.Diagnostics.CodeAnalysis;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvClient
{
    public bool GetPropertyBool(string name)
    {
        int rc = TryGetPropertyBoolCore(name, out bool value);
        MpvException.ThrowIfFailed(rc, $"GetPropertyBool('{name}')");
        return value;
    }

    public bool TryGetPropertyBool(string name, out bool value) =>
        TryGetPropertyBoolCore(name, out value) >= 0;

    public long GetPropertyInt64(string name)
    {
        int rc = TryGetPropertyInt64Core(name, out long value);
        MpvException.ThrowIfFailed(rc, $"GetPropertyInt64('{name}')");
        return value;
    }

    public bool TryGetPropertyInt64(string name, out long value) =>
        TryGetPropertyInt64Core(name, out value) >= 0;

    public double GetPropertyDouble(string name)
    {
        int rc = TryGetPropertyDoubleCore(name, out double value);
        MpvException.ThrowIfFailed(rc, $"GetPropertyDouble('{name}')");
        return value;
    }

    public bool TryGetPropertyDouble(string name, out double value) =>
        TryGetPropertyDoubleCore(name, out value) >= 0;

    public string GetPropertyString(string name)
    {
        int rc = TryGetPropertyStringCore(name, mpv_format.MPV_FORMAT_STRING, out string? value);
        MpvException.ThrowIfFailed(rc, $"GetPropertyString('{name}')");
        return value!;
    }

    public bool TryGetPropertyString(string name, [NotNullWhen(true)] out string? value) =>
        TryGetPropertyStringCore(name, mpv_format.MPV_FORMAT_STRING, out value) >= 0;

    public string GetPropertyOsdString(string name)
    {
        int rc = TryGetPropertyStringCore(name, mpv_format.MPV_FORMAT_OSD_STRING, out string? value);
        MpvException.ThrowIfFailed(rc, $"GetPropertyOsdString('{name}')");
        return value!;
    }

    public bool TryGetPropertyOsdString(string name, [NotNullWhen(true)] out string? value) =>
        TryGetPropertyStringCore(name, mpv_format.MPV_FORMAT_OSD_STRING, out value) >= 0;

    public MpvNode GetPropertyNode(string name)
    {
        int rc = TryGetPropertyNodeCore(name, out MpvNode? value);
        MpvException.ThrowIfFailed(rc, $"GetPropertyNode('{name}')");
        return value!;
    }

    public bool TryGetPropertyNode(string name, [NotNullWhen(true)] out MpvNode? value) =>
        TryGetPropertyNodeCore(name, out value) >= 0;

    public void SetProperty(string name, bool value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        int flag = value ? 1 : 0;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_FLAG, &flag);
            MpvException.ThrowIfFailed(rc, $"SetProperty('{name}')");
        }
    }

    public void SetProperty(string name, long value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_INT64, &value);
            MpvException.ThrowIfFailed(rc, $"SetProperty('{name}')");
        }
    }

    public void SetProperty(string name, double value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_DOUBLE, &value);
            MpvException.ThrowIfFailed(rc, $"SetProperty('{name}')");
        }
    }

    public void SetProperty(string name, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        using var valueBuf = new MpvMarshaling.Utf8CString(value, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        fixed (byte* valuePtr = valueBuf.Span)
        {
            int rc = NativeMethods.mpv_set_property_string(lease.Pointer, (sbyte*)namePtr, (sbyte*)valuePtr);
            MpvException.ThrowIfFailed(rc, $"SetProperty('{name}')");
        }
    }

    public void SetProperty(string name, MpvNode value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        using var nodeScope = MpvMarshaling.NativeMpvNodeScope.Create(value);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_NODE, &nodeScope.RootNode);
            MpvException.ThrowIfFailed(rc, $"SetProperty('{name}')");
        }
    }

    public void DeleteProperty(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_del_property(lease.Pointer, (sbyte*)namePtr);
            MpvException.ThrowIfFailed(rc, $"DeleteProperty('{name}')");
        }
    }

    public Task<bool> GetPropertyBoolAsync(string name, CancellationToken cancellationToken = default) =>
        GetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_FLAG, new PendingBoolPropertyMpvRequest(), cancellationToken);

    public Task<long> GetPropertyInt64Async(string name, CancellationToken cancellationToken = default) =>
        GetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_INT64, new PendingInt64PropertyMpvRequest(), cancellationToken);

    public Task<double> GetPropertyDoubleAsync(string name, CancellationToken cancellationToken = default) =>
        GetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_DOUBLE, new PendingDoublePropertyMpvRequest(), cancellationToken);

    public Task<string> GetPropertyStringAsync(string name, CancellationToken cancellationToken = default) =>
        GetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_STRING, new PendingStringPropertyMpvRequest(mpv_format.MPV_FORMAT_STRING), cancellationToken);

    public Task<string> GetPropertyOsdStringAsync(string name, CancellationToken cancellationToken = default) =>
        GetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_OSD_STRING, new PendingStringPropertyMpvRequest(mpv_format.MPV_FORMAT_OSD_STRING), cancellationToken);

    public Task<MpvNode> GetPropertyNodeAsync(string name, CancellationToken cancellationToken = default) =>
        GetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_NODE, new PendingNodePropertyMpvRequest(), cancellationToken);

    public Task SetPropertyAsync(string name, bool value, CancellationToken cancellationToken = default)
    {
        int flag = value ? 1 : 0;
        return SetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_FLAG, &flag, cancellationToken);
    }

    public Task SetPropertyAsync(string name, long value, CancellationToken cancellationToken = default) =>
        SetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_INT64, &value, cancellationToken);

    public Task SetPropertyAsync(string name, double value, CancellationToken cancellationToken = default) =>
        SetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_DOUBLE, &value, cancellationToken);

    public Task SetPropertyAsync(string name, string value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);

        using var valueBuf = new MpvMarshaling.Utf8CString(value, stackalloc byte[256]);
        fixed (byte* valuePtr = valueBuf.Span)
        {
            sbyte* strPtr = (sbyte*)valuePtr;
            return SetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_STRING, &strPtr, cancellationToken);
        }
    }

    public Task SetPropertyAsync(string name, MpvNode value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);

        using var nodeScope = MpvMarshaling.NativeMpvNodeScope.Create(value);
        return SetPropertyAsyncCore(name, mpv_format.MPV_FORMAT_NODE, &nodeScope.RootNode, cancellationToken);
    }

    public IDisposable ObservePropertyBool(string name, Action<MpvPropertyChange<bool>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return ObservePropertyCore(name, mpv_format.MPV_FORMAT_FLAG, new BoolPropertyObserver(handler));
    }

    public IDisposable ObservePropertyInt64(string name, Action<MpvPropertyChange<long>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return ObservePropertyCore(name, mpv_format.MPV_FORMAT_INT64, new Int64PropertyObserver(handler));
    }

    public IDisposable ObservePropertyDouble(string name, Action<MpvPropertyChange<double>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return ObservePropertyCore(name, mpv_format.MPV_FORMAT_DOUBLE, new DoublePropertyObserver(handler));
    }

    public IDisposable ObservePropertyString(string name, Action<MpvPropertyChange<string>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return ObservePropertyCore(name, mpv_format.MPV_FORMAT_STRING, new StringPropertyObserver(handler));
    }

    public IDisposable ObservePropertyNode(string name, Action<MpvPropertyChange<MpvNode>> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return ObservePropertyCore(name, mpv_format.MPV_FORMAT_NODE, new NodePropertyObserver(handler));
    }

    public IDisposable ObserveProperty(string name, Action<string> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        return ObservePropertyCore(name, mpv_format.MPV_FORMAT_NONE, new UntypedPropertyObserver(handler));
    }

    internal void UnobserveProperty(ulong observationId)
    {
        if (!_propertyObservers.TryRemove(observationId, out _))
            return;

        if (_handle.TryAcquire(out SafeMpvHandle.Lease lease))
        {
            using (lease)
                _ = NativeMethods.mpv_unobserve_property(lease.Pointer, observationId);
        }
    }

    private int TryGetPropertyBoolCore(string name, out bool value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        int flag = 0;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_get_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_FLAG, &flag);
            value = rc >= 0 && flag != 0;
            return rc;
        }
    }

    private int TryGetPropertyInt64Core(string name, out long value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        long result = 0;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_get_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_INT64, &result);
            value = rc >= 0 ? result : 0;
            return rc;
        }
    }

    private int TryGetPropertyDoubleCore(string name, out double value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        double result = 0;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_get_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_DOUBLE, &result);
            value = rc >= 0 ? result : 0;
            return rc;
        }
    }

    private int TryGetPropertyStringCore(string name, mpv_format format, [NotNullWhen(true)] out string? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        sbyte* strPtr = null;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_get_property(lease.Pointer, (sbyte*)namePtr, format, &strPtr);
            if (rc < 0)
            {
                value = null;
                return rc;
            }

            try
            {
                value = MpvMarshaling.DecodeUtf8(strPtr);
                return rc;
            }
            finally
            {
                if (strPtr is not null)
                    NativeMethods.mpv_free(strPtr);
            }
        }
    }

    private int TryGetPropertyNodeCore(string name, [NotNullWhen(true)] out MpvNode? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        mpv_node nativeNode = default;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_get_property(lease.Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_NODE, &nativeNode);
            if (rc < 0)
            {
                value = null;
                return rc;
            }

            try
            {
                value = MpvMarshaling.ReadNode(&nativeNode);
                return rc;
            }
            finally
            {
                NativeMethods.mpv_free_node_contents(&nativeNode);
            }
        }
    }

    private Task<TResult> GetPropertyAsyncCore<TResult>(
        string name,
        mpv_format format,
        PendingMpvRequestBase<TResult> request,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfCannotStartAsyncRequest();

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<TResult>(cancellationToken);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        ulong id = NextUserData();
        if (!TryRegisterPendingRequest(id, request))
            throw new ObjectDisposedException(nameof(MpvClient));

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        int rc;
        fixed (byte* namePtr = nameBuf.Span)
            rc = NativeMethods.mpv_get_property_async(lease.Pointer, id, (sbyte*)namePtr, format);

        if (rc < 0)
        {
            _pendingRequests.TryRemove(id, out _);
            return Task.FromException<TResult>(MpvException.FromErrorCode(rc, $"GetPropertyAsync('{name}')"));
        }

        request.AttachCancellation(this, id, cancellationToken, abortable: false);
        return request.Task;
    }

    private Task SetPropertyAsyncCore(
        string name,
        mpv_format format,
        void* data,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ThrowIfCannotStartAsyncRequest();

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled(cancellationToken);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        var request = new PendingVoidMpvRequest();
        ulong id = NextUserData();
        if (!TryRegisterPendingRequest(id, request))
            throw new ObjectDisposedException(nameof(MpvClient));

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        int rc;
        fixed (byte* namePtr = nameBuf.Span)
            rc = NativeMethods.mpv_set_property_async(lease.Pointer, id, (sbyte*)namePtr, format, data);

        if (rc < 0)
        {
            _pendingRequests.TryRemove(id, out _);
            return Task.FromException(MpvException.FromErrorCode(rc, $"SetPropertyAsync('{name}')"));
        }

        request.AttachCancellation(this, id, cancellationToken, abortable: false);
        return request.VoidTask;
    }

    private IDisposable ObservePropertyCore(string name, mpv_format format, IMpvPropertyObserver observer)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        ulong id = NextUserData();
        if (!TryRegisterPropertyObserver(id, observer))
            throw new ObjectDisposedException(nameof(MpvClient));

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        int rc;
        fixed (byte* namePtr = nameBuf.Span)
            rc = NativeMethods.mpv_observe_property(lease.Pointer, id, (sbyte*)namePtr, format);

        if (rc < 0)
        {
            _propertyObservers.TryRemove(id, out _);
            throw MpvException.FromErrorCode(rc, $"ObserveProperty('{name}')");
        }

        return new MpvPropertySubscription(this, id);
    }
}
