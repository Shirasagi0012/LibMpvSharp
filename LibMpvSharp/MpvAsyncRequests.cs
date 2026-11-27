using LibMpv.Interop;

namespace LibMpvSharp;

internal interface IPendingMpvRequest
{
    unsafe void CompleteFromNativeEvent(mpv_event* rawEvent);
    void Cancel(CancellationToken cancellationToken);
    void Fail(Exception exception);
}

internal abstract class PendingMpvRequestBase<TResult> : IPendingMpvRequest
{
    private readonly Lock _registrationLock = new();
    private readonly TaskCompletionSource<TResult> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private CancellationTokenRegistration _cancellationRegistration;
    private bool _completed;

    public Task<TResult> Task => _tcs.Task;

    public void AttachCancellation(MpvClient client, ulong requestId, CancellationToken cancellationToken, bool abortable)
    {
        if (!cancellationToken.CanBeCanceled)
            return;

        CancellationTokenRegistration registration = cancellationToken.Register(
            static state =>
            {
                var (owner, id, request, token, canAbort) =
                    ((MpvClient, ulong, IPendingMpvRequest, CancellationToken, bool))state!;
                owner.CancelPendingRequest(id, request, token, canAbort);
            },
            (client, requestId, (IPendingMpvRequest)this, cancellationToken, abortable));

        lock (_registrationLock)
        {
            if (_completed)
            {
                registration.Dispose();
                return;
            }

            _cancellationRegistration = registration;
        }
    }

    public unsafe void CompleteFromNativeEvent(mpv_event* rawEvent)
    {
        DisposeCancellationRegistration();

        if (rawEvent->error < 0)
        {
            _tcs.TrySetException(MpvException.FromErrorCode(rawEvent->error));
            return;
        }

        try
        {
            TResult result = ParseResult(rawEvent);
            _tcs.TrySetResult(result);
        }
        catch (Exception ex)
        {
            _tcs.TrySetException(ex);
        }
    }

    public void Cancel(CancellationToken cancellationToken)
    {
        DisposeCancellationRegistration();
        _tcs.TrySetCanceled(cancellationToken);
    }

    public void Fail(Exception exception)
    {
        DisposeCancellationRegistration();
        _tcs.TrySetException(exception);
    }

    protected abstract unsafe TResult ParseResult(mpv_event* rawEvent);

    private void DisposeCancellationRegistration()
    {
        CancellationTokenRegistration registration;
        lock (_registrationLock)
        {
            _completed = true;
            registration = _cancellationRegistration;
            _cancellationRegistration = default;
        }

        registration.Dispose();
    }
}

internal sealed class PendingVoidMpvRequest : PendingMpvRequestBase<bool>
{
    public Task VoidTask => Task;

    protected override unsafe bool ParseResult(mpv_event* rawEvent) => true;
}

internal sealed class PendingCommandResultMpvRequest : PendingMpvRequestBase<MpvNode>
{
    protected override unsafe MpvNode ParseResult(mpv_event* rawEvent)
    {
        if (rawEvent->data is null)
            return MpvNode.None;

        var commandEvent = (mpv_event_command*)rawEvent->data;
        return MpvMarshaling.ReadNode(&commandEvent->result);
    }
}

internal sealed class PendingBoolPropertyMpvRequest : PendingMpvRequestBase<bool>
{
    protected override unsafe bool ParseResult(mpv_event* rawEvent)
    {
        mpv_event_property* prop = GetRequiredProperty(rawEvent, mpv_format.MPV_FORMAT_FLAG);
        return *(int*)prop->data != 0;
    }

    internal static unsafe mpv_event_property* GetRequiredProperty(mpv_event* rawEvent, mpv_format expectedFormat)
    {
        var prop = (mpv_event_property*)rawEvent->data;
        if (prop is null || prop->format == mpv_format.MPV_FORMAT_NONE || prop->data is null)
            throw MpvException.FromErrorCode((int)mpv_error.MPV_ERROR_PROPERTY_UNAVAILABLE);

        if (prop->format != expectedFormat)
            throw MpvException.FromErrorCode((int)mpv_error.MPV_ERROR_PROPERTY_FORMAT);

        return prop;
    }
}

internal sealed class PendingInt64PropertyMpvRequest : PendingMpvRequestBase<long>
{
    protected override unsafe long ParseResult(mpv_event* rawEvent)
    {
        mpv_event_property* prop = PendingBoolPropertyMpvRequest.GetRequiredProperty(rawEvent, mpv_format.MPV_FORMAT_INT64);
        return *(long*)prop->data;
    }
}

internal sealed class PendingDoublePropertyMpvRequest : PendingMpvRequestBase<double>
{
    protected override unsafe double ParseResult(mpv_event* rawEvent)
    {
        mpv_event_property* prop = PendingBoolPropertyMpvRequest.GetRequiredProperty(rawEvent, mpv_format.MPV_FORMAT_DOUBLE);
        return *(double*)prop->data;
    }
}

internal sealed class PendingStringPropertyMpvRequest(mpv_format expectedFormat) : PendingMpvRequestBase<string>
{
    protected override unsafe string ParseResult(mpv_event* rawEvent)
    {
        mpv_event_property* prop = PendingBoolPropertyMpvRequest.GetRequiredProperty(rawEvent, expectedFormat);
        sbyte* strPtr = *(sbyte**)prop->data;
        return MpvMarshaling.DecodeUtf8(strPtr);
    }
}

internal sealed class PendingNodePropertyMpvRequest : PendingMpvRequestBase<MpvNode>
{
    protected override unsafe MpvNode ParseResult(mpv_event* rawEvent)
    {
        mpv_event_property* prop = PendingBoolPropertyMpvRequest.GetRequiredProperty(rawEvent, mpv_format.MPV_FORMAT_NODE);
        return MpvMarshaling.ReadNode((mpv_node*)prop->data);
    }
}
