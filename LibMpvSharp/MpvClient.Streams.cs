using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvClient
{
    public void RegisterStreamProtocol(string protocol, Func<string, Stream?> openStream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(openStream);

        RegisterCustomStreamProtocol(protocol, uri =>
        {
            Stream? stream = openStream(uri);
            return stream is null ? null : new ManagedStreamAdapter(stream, leaveOpen);
        });
    }

    public void RegisterCustomStreamProtocol(string protocol, Func<string, IMpvCustomStream?> openStream)
    {
        ArgumentException.ThrowIfNullOrEmpty(protocol);
        ArgumentNullException.ThrowIfNull(openStream);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        var registration = new MpvStreamCallbackBridge.ProtocolRegistration(openStream);
        GCHandle regHandle = GCHandle.Alloc(registration, GCHandleType.Normal);

        using var protocolBuf = new MpvMarshaling.Utf8CString(protocol, stackalloc byte[64]);
        int rc;
        fixed (byte* protocolPtr = protocolBuf.Span)
        {
            rc = NativeMethods.mpv_stream_cb_add_ro(
                lease.Pointer,
                (sbyte*)protocolPtr,
                (void*)GCHandle.ToIntPtr(regHandle),
                &MpvStreamCallbackBridge.OnNativeOpen);
        }

        if (rc < 0)
        {
            regHandle.Free();
            throw MpvException.FromErrorCode(rc, $"RegisterStreamProtocol('{protocol}')");
        }

        _coreTracker.TrackCoreLifetimeHandle(regHandle);
    }
}
