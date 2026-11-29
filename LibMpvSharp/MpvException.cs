using LibMpv.Interop;

namespace LibMpvSharp;

public sealed class MpvException : Exception
{
    public MpvError ErrorCode { get; }

    /// <summary>The description from libmpv for a native failure, or null for a managed error.</summary>
    public string? NativeErrorMessage { get; private init; }

    public MpvException(MpvError errorCode, string? message = null, Exception? innerException = null)
        : base(string.IsNullOrWhiteSpace(message) ? $"libmpv error {errorCode} ({(int)errorCode})" : message,
            innerException)
    {
        ErrorCode = errorCode;
    }

    internal static void ThrowIfFailed(int errorCode, string? context = null)
    {
        if (errorCode < 0)
            throw FromErrorCode(errorCode, context);
    }

    internal static unsafe MpvException FromErrorCode(int errorCode, string? context = null)
    {
        var code = (MpvError)errorCode;
        string nativeMessage = MpvMarshaling.DecodeUtf8(NativeMethods.mpv_error_string(errorCode));
        string message = string.IsNullOrEmpty(context)
            ? $"libmpv error {code} ({errorCode}): {nativeMessage}"
            : $"{context} failed with libmpv error {code} ({errorCode}): {nativeMessage}";

        return new MpvException(code, message) { NativeErrorMessage = nativeMessage };
    }
}
