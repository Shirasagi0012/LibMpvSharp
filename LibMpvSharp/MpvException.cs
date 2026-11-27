using LibMpv.Interop;

namespace LibMpvSharp;

public sealed class MpvException : Exception
{
    public MpvError ErrorCode { get; }

    public string NativeErrorMessage { get; }

    public MpvException(MpvError errorCode, string? message = null, Exception? innerException = null)
        : this(errorCode, GetNativeErrorString((int)errorCode), message, innerException)
    {
    }

    private MpvException(MpvError errorCode, string nativeMessage, string? message, Exception? innerException)
        : base(
            string.IsNullOrWhiteSpace(message)
                ? $"libmpv error {errorCode} ({(int)errorCode}): {nativeMessage}"
                : message,
            innerException)
    {
        ErrorCode = errorCode;
        NativeErrorMessage = nativeMessage;
    }

    internal static void ThrowIfFailed(int errorCode, string? context = null)
    {
        if (errorCode < 0)
            throw FromErrorCode(errorCode, context);
    }

    internal static MpvException FromErrorCode(int errorCode, string? context = null)
    {
        var code = (MpvError)errorCode;
        string nativeMessage = GetNativeErrorString(errorCode);
        string message = string.IsNullOrEmpty(context)
            ? $"libmpv error {code} ({errorCode}): {nativeMessage}"
            : $"{context} failed with libmpv error {code} ({errorCode}): {nativeMessage}";

        return new MpvException(code, nativeMessage, message, innerException: null);
    }

    private static unsafe string GetNativeErrorString(int errorCode)
    {
        try
        {
            sbyte* ptr = NativeMethods.mpv_error_string(errorCode);
            return MpvMarshaling.DecodeUtf8(ptr);
        }
        catch
        {
            return "unknown error";
        }
    }
}
