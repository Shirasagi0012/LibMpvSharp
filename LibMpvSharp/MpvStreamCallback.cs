using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using LibMpv.Interop;

namespace LibMpvSharp;

public interface IMpvCustomStream : IDisposable
{
    /// <summary>
    /// Reads bytes into <paramref name="buffer"/>.
    /// </summary>
    /// <returns>The number of bytes written, up to the length of the buffer,
    /// <c>0</c> at end of stream, or <c>-1</c> on error.</returns>
    int Read(Span<byte> buffer);

    bool CanSeek { get; }

    /// <summary>
    /// Seeks to the given absolute byte offset. Return the resulting stream offset,
    /// or a negative value on error / unsupported seek.
    /// </summary>
    long Seek(long offset);

    /// <summary>
    /// Total stream size in bytes, or <see langword="null"/> if unknown.
    /// </summary>
    long? Size { get; }

    /// <summary>
    /// Called from a separate thread to interrupt an in-flight <see cref="Read"/> or <see cref="Seek"/>.
    /// Implementations must be thread-safe and non-blocking.
    /// </summary>
    void Cancel();
}

internal sealed class ManagedStreamAdapter : IMpvCustomStream
{
    private readonly Stream _stream;
    private readonly CancellationTokenSource? _cts;
    private readonly bool _leaveOpen;
    private readonly Lock _cancelLock = new();
    private int _canceled;
    private int _disposed;

    public ManagedStreamAdapter(Stream stream, CancellationTokenSource? cts, bool leaveOpen)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable.", nameof(stream));

        _stream = stream;
        _cts = cts;
        _leaveOpen = leaveOpen;
    }

    public bool CanSeek => Volatile.Read(ref _disposed) == 0 && _stream.CanSeek;

    public long? Size
    {
        get
        {
            if (Volatile.Read(ref _disposed) != 0 || !_stream.CanSeek)
                return null;

            try
            {
                return _stream.Length;
            }
            catch (NotSupportedException)
            {
                return null;
            }
            catch (ObjectDisposedException)
            {
                return null;
            }
        }
    }

    public int Read(Span<byte> buffer)
    {
        if (Volatile.Read(ref _canceled) != 0 || Volatile.Read(ref _disposed) != 0)
            return -1;

        return _stream.Read(buffer);
    }

    public long Seek(long offset)
    {
        if (Volatile.Read(ref _canceled) != 0 || Volatile.Read(ref _disposed) != 0)
            return (long)mpv_error.MPV_ERROR_GENERIC;

        if (!_stream.CanSeek)
            return (long)mpv_error.MPV_ERROR_UNSUPPORTED;

        return _stream.Seek(offset, SeekOrigin.Begin);
    }

    public void Cancel()
    {
        Volatile.Write(ref _canceled, 1);

        CancellationTokenSource? cts;
        lock (_cancelLock)
        {
            if (Volatile.Read(ref _disposed) != 0)
                return;

            cts = _cts;
        }

        if (cts is null)
            return;

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? ctsToDispose;
        lock (_cancelLock)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            ctsToDispose = _cts;
        }

        try
        {
            ctsToDispose?.Dispose();
        }
        finally
        {
            if (!_leaveOpen)
                _stream.Dispose();
        }
    }
}

internal static unsafe class MpvStreamCallbackBridge
{
    private static readonly ConcurrentDictionary<long, StreamInstance> ActiveStreams = new();
    private static long s_nextStreamId;

    internal static int ActiveStreamCount => ActiveStreams.Count;

    internal sealed class ProtocolRegistration(Func<string, IMpvCustomStream?> openFactory)
    {
        public IMpvCustomStream? Open(string uri) => openFactory(uri);
    }

    internal sealed class StreamInstance(IMpvCustomStream stream)
    {
        private readonly Lock _stateLock = new();
        private bool _closed;

        public int Read(Span<byte> buffer)
        {
            int count = stream.Read(buffer);
            return count >= 0 && count <= buffer.Length ? count : -1;
        }

        public long Seek(long offset) => stream.Seek(offset);

        public long GetSize() => stream.Size ?? (long)mpv_error.MPV_ERROR_UNSUPPORTED;

        public void Cancel()
        {
            lock (_stateLock)
            {
                if (_closed)
                    return;

                stream.Cancel();
            }
        }

        public void Close()
        {
            lock (_stateLock)
            {
                if (_closed)
                    return;

                _closed = true;
            }

            stream.Dispose();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static int OnNativeOpen(void* userData, sbyte* uriPtr, mpv_stream_cb_info* info)
    {
        IMpvCustomStream? customStream = null;
        long registeredStreamId = 0;

        try
        {
            if (userData is null || info is null)
                return (int)mpv_error.MPV_ERROR_LOADING_FAILED;

            var regHandle = GCHandle.FromIntPtr((nint)userData);
            if (regHandle.Target is not ProtocolRegistration registration)
                return (int)mpv_error.MPV_ERROR_LOADING_FAILED;

            string uri = MpvMarshaling.DecodeUtf8(uriPtr);
            customStream = registration.Open(uri);
            if (customStream is null)
                return (int)mpv_error.MPV_ERROR_LOADING_FAILED;

            // Probe capabilities BEFORE registering in ActiveStreams so exceptions never leak an entry.
            bool canSeek = customStream.CanSeek;
            bool hasSize = customStream.Size.HasValue;

            var instance = new StreamInstance(customStream);
            long streamId = Interlocked.Increment(ref s_nextStreamId);
            if (!ActiveStreams.TryAdd(streamId, instance))
            {
                instance.Close();
                customStream = null;
                return (int)mpv_error.MPV_ERROR_LOADING_FAILED;
            }

            registeredStreamId = streamId;
            info->cookie = (void*)streamId;
            info->read_fn = &OnNativeRead;
            info->seek_fn = canSeek ? &OnNativeSeek : null;
            info->size_fn = hasSize ? &OnNativeSize : null;
            info->close_fn = &OnNativeClose;
            info->cancel_fn = &OnNativeCancel;
            return 0;
        }
        catch
        {
            if (registeredStreamId != 0 && ActiveStreams.TryRemove(registeredStreamId, out StreamInstance? removed))
            {
                try { removed.Close(); } catch { }
            }
            else if (customStream is not null)
            {
                try { customStream.Dispose(); } catch { }
            }

            return (int)mpv_error.MPV_ERROR_LOADING_FAILED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static long OnNativeRead(void* cookie, sbyte* buffer, ulong nbytes)
    {
        try
        {
            if (!ActiveStreams.TryGetValue((long)cookie, out StreamInstance? instance))
                return -1;

            if (nbytes == 0)
                return 0;

            if (buffer is null)
                return -1;

            int count = (int)Math.Min(nbytes, int.MaxValue);
            return instance.Read(new Span<byte>(buffer, count));
        }
        catch
        {
            return -1;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static long OnNativeSeek(void* cookie, long offset)
    {
        try
        {
            if (!ActiveStreams.TryGetValue((long)cookie, out StreamInstance? instance))
                return (long)mpv_error.MPV_ERROR_GENERIC;

            return instance.Seek(offset);
        }
        catch (NotSupportedException)
        {
            return (long)mpv_error.MPV_ERROR_UNSUPPORTED;
        }
        catch
        {
            return (long)mpv_error.MPV_ERROR_GENERIC;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static long OnNativeSize(void* cookie)
    {
        try
        {
            if (!ActiveStreams.TryGetValue((long)cookie, out StreamInstance? instance))
                return (long)mpv_error.MPV_ERROR_UNSUPPORTED;

            return instance.GetSize();
        }
        catch
        {
            return (long)mpv_error.MPV_ERROR_UNSUPPORTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeClose(void* cookie)
    {
        try
        {
            if (ActiveStreams.TryRemove((long)cookie, out StreamInstance? instance))
                instance.Close();
        }
        catch
        {
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeCancel(void* cookie)
    {
        try
        {
            if (ActiveStreams.TryGetValue((long)cookie, out StreamInstance? instance))
                instance.Cancel();
        }
        catch
        {
        }
    }
}
