using System.Diagnostics.CodeAnalysis;

namespace LibMpvSharp;

public readonly record struct MpvPropertyChange<T>(
    string Name,
    bool HasValue,
    T? Value)
{
    public bool TryGetValue([MaybeNullWhen(false)] out T value)
    {
        value = Value;
        return HasValue;
    }
}

public sealed class MpvStartFileEventArgs : EventArgs
{
    public long PlaylistEntryId { get; }

    public MpvStartFileEventArgs(long playlistEntryId)
    {
        PlaylistEntryId = playlistEntryId;
    }
}

public sealed class MpvEndFileEventArgs : EventArgs
{
    public MpvEndFileReason Reason { get; }

    public MpvError Error { get; }

    public long PlaylistEntryId { get; }

    public long PlaylistInsertId { get; }

    public int PlaylistInsertNumEntries { get; }

    public MpvEndFileEventArgs(
        MpvEndFileReason reason,
        MpvError error,
        long playlistEntryId,
        long playlistInsertId,
        int playlistInsertNumEntries)
    {
        Reason = reason;
        Error = error;
        PlaylistEntryId = playlistEntryId;
        PlaylistInsertId = playlistInsertId;
        PlaylistInsertNumEntries = playlistInsertNumEntries;
    }
}

public sealed class MpvLogMessageEventArgs : EventArgs
{
    public string Prefix { get; }

    public string LevelName { get; }

    public string Text { get; }

    public MpvLogLevel LogLevel { get; }

    public MpvLogMessageEventArgs(string prefix, string levelName, string text, MpvLogLevel logLevel)
    {
        Prefix = prefix;
        LevelName = levelName;
        Text = text;
        LogLevel = logLevel;
    }
}

public sealed class MpvClientMessageEventArgs : EventArgs
{
    public IReadOnlyList<string> Arguments { get; }

    public MpvClientMessageEventArgs(IReadOnlyList<string> arguments)
    {
        Arguments = arguments;
    }
}

public sealed class MpvRawEventArgs : EventArgs
{
    public MpvEventId EventId { get; }

    public MpvError Error { get; }

    public ulong ReplyUserData { get; }

    public MpvRawEventArgs(MpvEventId eventId, MpvError error, ulong replyUserData)
    {
        EventId = eventId;
        Error = error;
        ReplyUserData = replyUserData;
    }
}

public sealed class MpvUnhandledExceptionEventArgs : EventArgs
{
    public Exception Exception { get; }

    public MpvUnhandledExceptionEventArgs(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Exception = exception;
    }
}
