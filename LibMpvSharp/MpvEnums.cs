using LibMpv.Interop;

namespace LibMpvSharp;

public enum MpvError
{
    Success = mpv_error.MPV_ERROR_SUCCESS,
    EventQueueFull = mpv_error.MPV_ERROR_EVENT_QUEUE_FULL,
    NoMemory = mpv_error.MPV_ERROR_NOMEM,
    Uninitialized = mpv_error.MPV_ERROR_UNINITIALIZED,
    InvalidParameter = mpv_error.MPV_ERROR_INVALID_PARAMETER,
    OptionNotFound = mpv_error.MPV_ERROR_OPTION_NOT_FOUND,
    OptionFormat = mpv_error.MPV_ERROR_OPTION_FORMAT,
    OptionError = mpv_error.MPV_ERROR_OPTION_ERROR,
    PropertyNotFound = mpv_error.MPV_ERROR_PROPERTY_NOT_FOUND,
    PropertyFormat = mpv_error.MPV_ERROR_PROPERTY_FORMAT,
    PropertyUnavailable = mpv_error.MPV_ERROR_PROPERTY_UNAVAILABLE,
    PropertyError = mpv_error.MPV_ERROR_PROPERTY_ERROR,
    Command = mpv_error.MPV_ERROR_COMMAND,
    LoadingFailed = mpv_error.MPV_ERROR_LOADING_FAILED,
    AudioOutputInitFailed = mpv_error.MPV_ERROR_AO_INIT_FAILED,
    VideoOutputInitFailed = mpv_error.MPV_ERROR_VO_INIT_FAILED,
    NothingToPlay = mpv_error.MPV_ERROR_NOTHING_TO_PLAY,
    UnknownFormat = mpv_error.MPV_ERROR_UNKNOWN_FORMAT,
    Unsupported = mpv_error.MPV_ERROR_UNSUPPORTED,
    NotImplemented = mpv_error.MPV_ERROR_NOT_IMPLEMENTED,
    Generic = mpv_error.MPV_ERROR_GENERIC,
}

public enum MpvLogLevel : uint
{
    None = mpv_log_level.MPV_LOG_LEVEL_NONE,
    Fatal = mpv_log_level.MPV_LOG_LEVEL_FATAL,
    Error = mpv_log_level.MPV_LOG_LEVEL_ERROR,
    Warn = mpv_log_level.MPV_LOG_LEVEL_WARN,
    Info = mpv_log_level.MPV_LOG_LEVEL_INFO,
    Verbose = mpv_log_level.MPV_LOG_LEVEL_V,
    Debug = mpv_log_level.MPV_LOG_LEVEL_DEBUG,
    Trace = mpv_log_level.MPV_LOG_LEVEL_TRACE,
}

public enum MpvEndFileReason : uint
{
    EndOfFile = mpv_end_file_reason.MPV_END_FILE_REASON_EOF,
    Stop = mpv_end_file_reason.MPV_END_FILE_REASON_STOP,
    Quit = mpv_end_file_reason.MPV_END_FILE_REASON_QUIT,
    Error = mpv_end_file_reason.MPV_END_FILE_REASON_ERROR,
    Redirect = mpv_end_file_reason.MPV_END_FILE_REASON_REDIRECT,
}

public enum MpvEventId : uint
{
    None = mpv_event_id.MPV_EVENT_NONE,
    Shutdown = mpv_event_id.MPV_EVENT_SHUTDOWN,
    LogMessage = mpv_event_id.MPV_EVENT_LOG_MESSAGE,
    GetPropertyReply = mpv_event_id.MPV_EVENT_GET_PROPERTY_REPLY,
    SetPropertyReply = mpv_event_id.MPV_EVENT_SET_PROPERTY_REPLY,
    CommandReply = mpv_event_id.MPV_EVENT_COMMAND_REPLY,
    StartFile = mpv_event_id.MPV_EVENT_START_FILE,
    EndFile = mpv_event_id.MPV_EVENT_END_FILE,
    FileLoaded = mpv_event_id.MPV_EVENT_FILE_LOADED,
    Idle = mpv_event_id.MPV_EVENT_IDLE,
    Tick = mpv_event_id.MPV_EVENT_TICK,
    ClientMessage = mpv_event_id.MPV_EVENT_CLIENT_MESSAGE,
    VideoReconfig = mpv_event_id.MPV_EVENT_VIDEO_RECONFIG,
    AudioReconfig = mpv_event_id.MPV_EVENT_AUDIO_RECONFIG,
    Seek = mpv_event_id.MPV_EVENT_SEEK,
    PlaybackRestart = mpv_event_id.MPV_EVENT_PLAYBACK_RESTART,
    PropertyChange = mpv_event_id.MPV_EVENT_PROPERTY_CHANGE,
    QueueOverflow = mpv_event_id.MPV_EVENT_QUEUE_OVERFLOW,
    Hook = mpv_event_id.MPV_EVENT_HOOK,
}

public enum MpvNodeKind
{
    None = 0,
    String = 1,
    Bool = 2,
    Int64 = 3,
    Double = 4,
    Array = 5,
    Map = 6,
    ByteArray = 7,
}

public enum MpvEventPumpMode
{
    Wakeup = 0,
    DedicatedThread = 1,
    Manual = 2,
}

internal static class MpvLogLevelExtensions
{
    public static string ToNativeLevelString(this MpvLogLevel level) =>
        level switch
        {
            MpvLogLevel.None => "no",
            MpvLogLevel.Fatal => "fatal",
            MpvLogLevel.Error => "error",
            MpvLogLevel.Warn => "warn",
            MpvLogLevel.Info => "info",
            MpvLogLevel.Verbose => "v",
            MpvLogLevel.Debug => "debug",
            MpvLogLevel.Trace => "trace",
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unsupported log level."),
        };
}
