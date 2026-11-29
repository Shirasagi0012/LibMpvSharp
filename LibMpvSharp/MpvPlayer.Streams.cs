using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public sealed unsafe partial class MpvPlayer
{
    // The player owns each factory. A native callback cookie must not root the player
    // through a factory that captures it.
    private Dictionary<GCHandle, Func<string, IMpvCustomStream?>>? _streamRegistrations;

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

    /// <summary>Registers a stream factory for the lifetime of this player.</summary>
    /// <remarks>libmpv invokes the factory and stream callbacks on its own threads.
    /// Calling back into the same player or waiting for it to close from those callbacks can deadlock.</remarks>
    public void RegisterCustomStreamProtocol(string protocol, Func<string, IMpvCustomStream?> openStream)
    {
        ArgumentException.ThrowIfNullOrEmpty(protocol);
        ArgumentNullException.ThrowIfNull(openStream);

        using var protocolBuf = new MpvMarshaling.Utf8CString(protocol, stackalloc byte[64]);
        lock (_lifecycleLock)
        {
            ThrowIfDisposed();
            var registrations = _streamRegistrations ??= [];
            GCHandle factory = GCHandle.Alloc(openStream, GCHandleType.WeakTrackResurrection);
            try
            {
                registrations.Add(factory, openStream);
                fixed (byte* protocolPtr = protocolBuf.Span)
                {
                    int rc = NativeMethods.mpv_stream_cb_add_ro(
                        (mpv_handle*)_handle.DangerousGetHandle(), (sbyte*)protocolPtr,
                        (void*)GCHandle.ToIntPtr(factory), &MpvStreamCallbackBridge.OnNativeOpen);
                    if (rc < 0)
                        throw MpvException.FromErrorCode(rc, $"RegisterStreamProtocol('{protocol}')");
                }
            }
            catch
            {
                registrations.Remove(factory);
                factory.Free();
                throw;
            }
        }
    }

    private void ReleaseStreamRegistrations()
    {
        if (_streamRegistrations is null)
            return;

        foreach (GCHandle factory in _streamRegistrations.Keys)
            factory.Free();
        _streamRegistrations = null;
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
