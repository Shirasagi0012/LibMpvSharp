using System.Diagnostics.CodeAnalysis;

namespace LibMpvSharp;

/// <summary>A property observation that may carry a value. libmpv omits the value when it cannot read the property.</summary>
public readonly record struct MpvPropertyChange<T>(string Name) where T : notnull
{
    private readonly T? _value;

    public MpvPropertyChange(string name, T value) : this(name)
    {
        ArgumentNullException.ThrowIfNull(value);
        _value = value;
        HasValue = true;
    }

    public bool HasValue { get; }

    public bool TryGetValue([MaybeNullWhen(false)] out T value)
    {
        value = _value!;
        return HasValue;
    }

    [return: NotNullIfNotNull(nameof(fallback))]
    public T? GetValueOrDefault(T? fallback) => HasValue ? _value : fallback;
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
