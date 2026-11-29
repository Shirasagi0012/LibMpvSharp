using LibMpv.Interop;

namespace LibMpvSharp;

internal interface IMpvPropertyObserver
{
    unsafe void OnPropertyChange(mpv_event_property* property);
}

internal sealed class BoolPropertyObserver(Action<MpvPropertyChange<bool>> handler) : IMpvPropertyObserver
{
    public unsafe void OnPropertyChange(mpv_event_property* property)
    {
        string name = MpvMarshaling.DecodeUtf8(property->name);
        if (property->format == mpv_format.MPV_FORMAT_FLAG && property->data is not null)
            handler(new(name, *(int*)property->data != 0));
        else
            handler(new(name));
    }
}

internal sealed class Int64PropertyObserver(Action<MpvPropertyChange<long>> handler) : IMpvPropertyObserver
{
    public unsafe void OnPropertyChange(mpv_event_property* property)
    {
        string name = MpvMarshaling.DecodeUtf8(property->name);
        if (property->format == mpv_format.MPV_FORMAT_INT64 && property->data is not null)
            handler(new(name, *(long*)property->data));
        else
            handler(new(name));
    }
}

internal sealed class DoublePropertyObserver(Action<MpvPropertyChange<double>> handler) : IMpvPropertyObserver
{
    public unsafe void OnPropertyChange(mpv_event_property* property)
    {
        string name = MpvMarshaling.DecodeUtf8(property->name);
        if (property->format == mpv_format.MPV_FORMAT_DOUBLE && property->data is not null)
            handler(new(name, *(double*)property->data));
        else
            handler(new(name));
    }
}

internal sealed class StringPropertyObserver(Action<MpvPropertyChange<string>> handler) : IMpvPropertyObserver
{
    public unsafe void OnPropertyChange(mpv_event_property* property)
    {
        string name = MpvMarshaling.DecodeUtf8(property->name);
        if (property->format == mpv_format.MPV_FORMAT_STRING && property->data is not null)
            handler(new(name, MpvMarshaling.DecodeUtf8(*(sbyte**)property->data)));
        else
            handler(new(name));
    }
}

internal sealed class NodePropertyObserver(Action<MpvPropertyChange<MpvNode>> handler) : IMpvPropertyObserver
{
    public unsafe void OnPropertyChange(mpv_event_property* property)
    {
        string name = MpvMarshaling.DecodeUtf8(property->name);
        if (property->format == mpv_format.MPV_FORMAT_NODE && property->data is not null)
            handler(new(name, MpvMarshaling.ReadNode((mpv_node*)property->data)));
        else
            handler(new(name));
    }
}

internal sealed class UntypedPropertyObserver(Action<string> handler) : IMpvPropertyObserver
{
    public unsafe void OnPropertyChange(mpv_event_property* property)
    {
        handler(MpvMarshaling.DecodeUtf8(property->name));
    }
}

internal sealed class MpvPropertySubscription : IDisposable
{
    private MpvClient? _client;
    private readonly ulong _observationId;

    public MpvPropertySubscription(MpvClient client, ulong observationId)
    {
        _client = client;
        _observationId = observationId;
    }

    public void Dispose()
    {
        MpvClient? client = Interlocked.Exchange(ref _client, null);
        client?.UnobserveProperty(_observationId);
    }
}
