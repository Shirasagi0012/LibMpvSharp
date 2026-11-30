using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Playback() => Section("playback", "Playback", pages:
    [
        Page("start-end", "Start and finish",
        [
            Group("Startup and initialization failures",
            [
                Option("pause", "Pause playback", Toggle(), Mpv.Live),
                Option("stop-playback-on-init-failure", "Stop if audio or video initialization fails", Toggle(), Mpv.OnNextFile),
            ]),
            Group("File and session behavior at the end",
            [
                Option("keep-open", "Keep the file open at the end", Choice(), Mpv.Live)
                    .Description("always prevents automatic advancement to the next entry; yes keeps only the last playlist entry open."),
                Option("keep-open-pause", "Pause when keeping the file open", Toggle(), Mpv.Live)
                    .RelatedTo("keep-open"),
                Option("idle", "Keep the playback core idle after the playlist ends", Choice(), Mpv.HostManaged)
                    .Description("libmpv stays idle by default; the host manages closing the application window and ending the player session."),
            ]),
            Group("Still images",
            [
                Option("image-display-duration", "Still image display duration", FormatValue("seconds|inf"), Mpv.Live),
            ]),
        ]),
        Page("queue", "Playlist and looping",
        [
            Group("Playback order",
            [
                Option("shuffle", "Shuffle playback order", Toggle(), Mpv.OnNextFile)
                    .Description("Affects the initial playlist, loaded playlists, and playlist loops; use the shuffle command to reorder an existing playlist."),
                Option("playlist-start", "Starting playlist entry", FormatValue("auto|no|zero-based index"), Mpv.OnNextFile),
            ]),
            Group("File and playlist loops",
            [
                Option("loop-file", "Loop the current file", FormatValue("no|inf|yes|0–10000 repeats"), Mpv.Live)
                    .Description("The count is the number of returns to the start of the file; 1 plays the file one additional time."),
                Option("loop-playlist", "Loop the playlist", FormatValue("no|inf|yes|force|1–10000 passes"), Mpv.Live)
                    .Description("The count is the number of complete passes through the playlist; 1 plays it once."),
            ]),
            Group("A–B loop",
            [
                Option("ab-loop-a", "Loop start", Time(), Mpv.Live),
                Option("ab-loop-b", "Loop end", Time(), Mpv.Live),
                Option("ab-loop-count", "A–B loop count", FormatValue("inf|non-negative integer"), Mpv.Live),
            ]),
        ]),
        Page("range-speed", "Playback range and speed",
        [
            Group("Playback range",
            [
                Option("start", "Start time", Time(), Mpv.OnNextFile)
                    .Description("Accepts a time, percentage, chapter (#N), or none; negative times are relative to the end of the file."),
                Option("end", "End time", Time(), Mpv.Live),
                Option("length", "Playback duration", Time(), Mpv.Live)
                    .Description("Measured from the start position; if an end time is also set, playback stops at whichever limit is reached first."),
                Option("frames", "Playback frame limit", FormatValue("all|non-negative integer"), Mpv.OnNextFile),
            ]),
            Group("Speed, direction, and stepping",
            [
                Option("speed", "Playback speed", Number("x"), Mpv.Live),
                Option("play-direction", "Playback direction", Choice(), Mpv.Live)
                    .Description("Reverse playback depends on the file's seeking and demuxing behavior; changing direction triggers a seek."),
                Option("sstep", "Time to skip after each frame", Number("s"), Mpv.Live)
                    .Description("Browse the video at fixed time intervals."),
            ]),
            Group("Reverse decoding buffers",
            [
                Option("video-reversal-buffer", "Reverse video buffer limit", Size(), Mpv.OnNextFile),
                Option("audio-reversal-buffer", "Reverse audio buffer limit", Size(), Mpv.OnNextFile),
                Option("video-backward-overlap", "Reverse video decoding overlap", FormatValue("auto|non-negative integer"), Mpv.OnNextFile),
                Option("audio-backward-overlap", "Reverse audio decoding overlap", FormatValue("auto|non-negative integer"), Mpv.OnNextFile),
                Option("video-backward-batch", "Video keyframe ranges per reverse batch", Integer(), Mpv.OnNextFile),
                Option("audio-backward-batch", "Audio keyframe ranges per reverse batch", Integer(), Mpv.OnNextFile),
                Option("demuxer-backward-playback-step", "Reverse demuxing seek step", Number("s"), Mpv.OnNextFile),
            ]),
        ]),
        Page("seek-chapters", "Seeking and chapters",
        [
            Group("Seeking behavior",
            [
                Option("hr-seek", "High-resolution seeking mode", Choice(), Mpv.Live),
                Option("hr-seek-demuxer-offset", "High-resolution seek demuxer offset", Number("s"), Mpv.Live),
                Option("hr-seek-framedrop", "Drop intermediate frames during high-resolution seeks", Toggle(), Mpv.Live),
                Option("index", "Seek index handling", Choice(), Mpv.OnNextFile),
                Option("chapter-seek-threshold", "Previous chapter seek threshold", Number("s"), Mpv.Live),
            ]),
            Group("Chapters and linked segments",
            [
                Option("ordered-chapters", "Follow ordered chapters", Toggle(), Mpv.OnNextFile),
                Option("ordered-chapters-files", "Linked files list for ordered chapters", FilePicker(), Mpv.OnNextFile),
                Option("chapters-file", "External chapter file", FilePicker(), Mpv.OnNextFile),
                Option("chapter-merge-threshold", "Adjacent chapter merge threshold", Number("ms"), Mpv.OnNextFile),
            ]),
        ]),
        Page("tracks", "Tracks and program arrangement",
        [
            Group("Automatic track selection",
            [
                Option("track-auto-selection", "Select media tracks automatically", Toggle(), Mpv.OnNextFile),
                Option("show-dependent-tracks", "Show dependent tracks", Toggle(), Mpv.OnNextFile),
            ]),
            Group("Media editions and disc titles",
            [
                Option("edition", "Media edition or disc title", FormatValue("auto|title index"), Mpv.OnNextFile),
                Option("flatten-editions", "Expand media editions into playlist entries", Toggle(), Mpv.OnNextFile),
            ]),
            Group("Multiple-track processing graph",
            [
                Option("lavfi-complex", "Complex audio/video filter graph", Expression(), Mpv.Live)
                    .Description("Use aidN, vidN, ao, and vo to connect tracks; changing the graph reconnects the tracks. The regular af/vf chains run afterward."),
            ]),
        ]),
        Page("sync", "Clocks and synchronization",
        [
            Group("Synchronization reference",
            [
                Option("video-sync", "Audio/video synchronization mode", Choice(), Mpv.Live)
                    .Description("Display synchronization modes depend on the output backend's vertical synchronization and presentation feedback; the option value alone does not confirm actual presentation behavior."),
                Option("audio-delay", "Audio delay", Number("s"), Mpv.Live),
                Option("initial-audio-sync", "Synchronize audio when playback starts", Toggle(), Mpv.OnNextFile),
                Option("untimed", "Disable playback timing limits", Toggle(), Mpv.Live)
                    .Description("For throughput measurements or special outputs; playback does not wait for normal presentation times."),
            ]),
            Group("Synchronization correction",
            [
                Option("mc", "Maximum synchronization correction per frame", Number("s/frame"), Mpv.Live),
                Option("autosync", "Audio clock smoothing factor", FormatValue("no|non-negative integer"), Mpv.Live),
                Option("video-sync-max-video-change", "Maximum video speed adjustment", Number("%"), Mpv.Live)
                    .EffectiveWhen("video-sync=display-*", "Used only in display synchronization modes."),
                Option("video-sync-max-audio-change", "Maximum additional audio speed adjustment", Number("%"), Mpv.Live)
                    .EffectiveWhen("video-sync=display-*", "Compensates for audio/video drift in display synchronization modes."),
                Option("video-sync-max-factor", "Maximum display frame rate matching factor", Integer("x"), Mpv.Live)
                    .EffectiveWhen("video-sync=display-*", "Controls the search for a match between video frame rate and display refresh rate."),
            ]),
            Group("Display timing",
            [
                Option("display-fps-override", "Override display refresh rate", Number("Hz"), Mpv.Live)
                    .EffectiveWhen("video-sync=display-*", "Overrides the refresh rate used for synchronization calculations without changing the system display mode."),
                Option("video-timing-offset", "Render timing offset", Number("s"), Mpv.Live)
                    .EffectiveWhen("video-sync=audio", "Controls how early video frames are prepared in audio clock mode."),
            ]),
            Group("Timestamp interpretation",
            [
                Option("rebase-start-time", "Rebase the file start time to zero", Toggle(), Mpv.OnNextFile),
                Option("correct-pts", "Use container timestamps", Toggle(), Mpv.OnNextFile)
                    .Description("When disabled, timing uses a fixed frame rate, which may affect filters, subtitles, and seeking."),
                Option("container-fps-override", "Override container frame rate", Number("fps"), Mpv.OnNextFile)
                    .RelatedTo("correct-pts"),
            ]),
        ]),
        Page("resume", "History and resume",
        [
            Group("Playback position",
            [
                Option("save-position-on-quit", "Save position when quitting or replacing media", Toggle(), Mpv.Live)
                    .Description("Does not cover every way playback can stop; advancing to the next file does not automatically save the position."),
                Option("resume-playback", "Resume from the saved position", Toggle(), Mpv.OnNextFile),
                Option("resume-playback-check-mtime", "Check file modification time before resuming", Toggle(), Mpv.OnNextFile),
                Option("watch-later-options", "Options saved with the playback position", OrderedList(), Mpv.Live),
                Option("watch-later-dir", "Saved position directory", FolderPicker(), Mpv.OnNextFile),
            ]),
            Group("File identification for saved positions",
            [
                Option("ignore-path-in-watch-later-config", "Match saved positions by filename only", Toggle(), Mpv.OnNextFile),
                Option("write-filename-in-watch-later-config", "Include the media filename in saved position files", Toggle(), Mpv.Live),
            ]),
            Group("Playback history",
            [
                Option("save-watch-history", "Record playback history", Toggle(), Mpv.OnNextFile),
                Option("watch-history-path", "Playback history file", FilePicker(), Mpv.OnNextFile),
            ]),
        ]),
    ]);
}
