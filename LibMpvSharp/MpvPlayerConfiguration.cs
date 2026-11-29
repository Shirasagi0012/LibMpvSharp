using LibMpv.Interop;

namespace LibMpvSharp;

/// <summary>Sets native startup options during the synchronous configuration callback passed to <see cref="MpvPlayer.Create"/>.</summary>
public readonly unsafe ref struct MpvPlayerConfiguration
{
    private readonly mpv_handle* _pointer;

    internal MpvPlayerConfiguration(mpv_handle* pointer) => _pointer = pointer;

    private mpv_handle* Pointer => _pointer is not null
        ? _pointer
        : throw new InvalidOperationException("Use the configuration supplied by MpvPlayer.Create.");

    public void SetOption(string name, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        using var valueBuf = new MpvMarshaling.Utf8CString(value, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        fixed (byte* valuePtr = valueBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option_string(Pointer, (sbyte*)namePtr, (sbyte*)valuePtr);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, bool value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        int flag = value ? 1 : 0;

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_FLAG, &flag);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, long value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_INT64, &value);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, double value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_DOUBLE, &value);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void SetOption(string name, MpvNode value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);

        using var nameBuf = new MpvMarshaling.Utf8CString(name, stackalloc byte[256]);
        using var nodeScope = MpvMarshaling.NativeMpvNodeScope.Create(value);

        fixed (byte* namePtr = nameBuf.Span)
        {
            int rc = NativeMethods.mpv_set_option(Pointer, (sbyte*)namePtr, mpv_format.MPV_FORMAT_NODE, &nodeScope.RootNode);
            MpvException.ThrowIfFailed(rc, $"SetOption('{name}')");
        }
    }

    public void LoadConfigFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);

        using var pathBuf = new MpvMarshaling.Utf8CString(filePath, stackalloc byte[256]);

        fixed (byte* pathPtr = pathBuf.Span)
        {
            int rc = NativeMethods.mpv_load_config_file(Pointer, (sbyte*)pathPtr);
            MpvException.ThrowIfFailed(rc, $"LoadConfigFile('{filePath}')");
        }
    }
}
