using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvClient
{
    /// <summary>
    /// Registers a read-only custom protocol backed by a standard <see cref="Stream"/>.
    /// Intended for streams whose synchronous <see cref="Stream.Read(Span{byte})"/> returns promptly
    /// (such as <see cref="MemoryStream"/> or <see cref="FileStream"/>).
    /// For potentially long-blocking sources (network streams, pipes), use the
    /// <see cref="RegisterStreamProtocol(string, Func{string, CancellationToken, Stream?}, bool)"/>
    /// overload or <see cref="RegisterCustomStreamProtocol"/>.
    /// </summary>
    public void RegisterStreamProtocol(string protocol, Func<string, Stream?> openStream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        RegisterManagedStreamProtocolCore(protocol, (uri, _) => openStream(uri), createCts: false, leaveOpen);
    }

    /// <summary>
    /// Registers a read-only custom protocol backed by a <see cref="Stream"/> whose factory receives
    /// a <see cref="CancellationToken"/> that is signaled when libmpv cancels the stream (for example
    /// on stop, seek, or shutdown), allowing callers to abort blocking I/O while honoring
    /// <paramref name="leaveOpen"/>.
    /// </summary>
    public void RegisterStreamProtocol(
        string protocol,
        Func<string, CancellationToken, Stream?> openStream,
        bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        RegisterManagedStreamProtocolCore(protocol, openStream, createCts: true, leaveOpen);
    }

    public void RegisterCustomStreamProtocol(string protocol, Func<string, IMpvCustomStream?> openStream)
    {
        ArgumentException.ThrowIfNullOrEmpty(protocol);
        ArgumentNullException.ThrowIfNull(openStream);

        using SafeMpvHandle.Lease lease = AcquireActiveHandle();
        using var protocolBuf = new MpvMarshaling.Utf8CString(protocol, stackalloc byte[64]);
        var registration = new MpvStreamCallbackBridge.ProtocolRegistration(openStream);
        GCHandle regHandle = GCHandle.Alloc(registration, GCHandleType.Normal);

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

    private void RegisterManagedStreamProtocolCore(
        string protocol,
        Func<string, CancellationToken, Stream?> openStream,
        bool createCts,
        bool leaveOpen)
    {
        RegisterCustomStreamProtocol(protocol, uri =>
        {
            CancellationTokenSource? cts = createCts ? new CancellationTokenSource() : null;
            Stream? stream = null;
            try
            {
                stream = openStream(uri, cts?.Token ?? CancellationToken.None);
                if (stream is null)
                {
                    cts?.Dispose();
                    return null;
                }

                if (!stream.CanRead)
                {
                    if (!leaveOpen)
                        stream.Dispose();

                    cts?.Dispose();
                    return null;
                }

                return new ManagedStreamAdapter(stream, cts, leaveOpen);
            }
            catch
            {
                if (stream is not null && !leaveOpen)
                {
                    try { stream.Dispose(); } catch { }
                }

                cts?.Dispose();
                throw;
            }
        });
    }
}
