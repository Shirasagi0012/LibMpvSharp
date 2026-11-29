using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Sources() => Section("sources", "Media sources and loading", pages:
    [
        Page("files", "Files and directories",
        [
            Group("Directory and playlist expansion",
            [
                Option("directory-mode", "Subdirectory expansion mode", Choice(), Mpv.OnNextFile),
                Option("directory-filter-types", "Media types included from directories", OrderedList(), Mpv.OnNextFile),
                Option("autocreate-playlist", "Create a playlist when opening a file", Choice(), Mpv.OnNextFile),
                Option("playlist", "Load a playlist", ActionEditor(), Mpv.Action)
                    .Description("Use the loadlist command to load playlists with libmpv; the playlist property reads the current playlist."),
                Option("playlist-inherit-options", "Inherit playlist file options in entries", Choice(), Mpv.OnNextFile),
                Option("merge-files", "Play multiple inputs as one concatenated file", Toggle(), Mpv.OnNextFile),
                Option("rar-list-all-volumes", "List contents from all RAR volumes", Toggle(), Mpv.OnNextFile),
            ]),
            Group("File type recognition",
            [
                Option("video-exts", "Video file extensions", OrderedList(), Mpv.OnNextFile),
                Option("audio-exts", "Audio file extensions", OrderedList(), Mpv.OnNextFile),
                Option("image-exts", "Image file extensions", OrderedList(), Mpv.OnNextFile),
                Option("archive-exts", "Archive file extensions", OrderedList(), Mpv.OnNextFile),
                Option("playlist-exts", "Playlist file extensions", OrderedList(), Mpv.OnNextFile),
            ]),
            Group("Media references",
            [
                Option("access-references", "Follow external references in media", Toggle(), Mpv.OnNextFile)
                    .Description("Affects referenced files, ordered chapters, archives, and similar sources; associated subtitles and audio tracks are managed by automatic loading options."),
                Option("load-unsafe-playlists", "Allow special protocols in playlists", Toggle(), Mpv.OnNextFile),
            ]),
        ]),
        Page("resources", "Associated resources and media information",
        [
            Group("External media and automatic loading",
            [
                Option("external-files", "Additional external media files", FileList(), Mpv.OnNextFile)
                    .Description("Adds every track from the file to the current media, including tracks other than audio and subtitles."),
                Option("autoload-files", "Load and select associated files automatically", Toggle(), Mpv.OnNextFile)
                    .Description("Controls automatic loading and selection of external audio tracks, subtitles, and cover art; does not control playlist expansion or ordered chapters."),
            ]),
            Group("Cover art",
            [
                Option("cover-art-files", "External cover art files", FileList(), Mpv.OnNextFile),
                Option("cover-art-auto", "Automatic cover art matching mode", Choice(), Mpv.OnNextFile),
                Option("cover-art-whitelist", "Preferred cover art filenames", OrderedList(), Mpv.OnNextFile),
                Option("audio-display", "Cover art display mode for audio media", Choice(), Mpv.OnNextFile),
            ]),
            Group("Title and tags",
            [
                Option("force-media-title", "Override media title", Text(), Mpv.Live),
                Option("display-tags", "Media tags to display", OrderedList(), Mpv.OnNextFile),
                Option("metadata-codepage", "Media metadata encoding", Text(), Mpv.OnNextFile),
            ]),
        ]),
        Page("online", "Online media extraction",
        [
            Group("Website media extraction",
            [
                Option("ytdl", "Enable website media extraction", Toggle(), Mpv.Live)
                    .Description("Uses mpv's ytdl hook script and an external media extraction tool."),
                Option("ytdl-format", "Online media format selection", Expression(), Mpv.OnNextFile),
                Option("ytdl-raw-options", "Additional extractor options", KeyValues(), Mpv.OnNextFile),
            ]),
        ]),
        Page("network", "Network connections",
        [
            Group("HTTP requests",
            [
                Option("user-agent", "User agent", Text(), Mpv.OnNextFile),
                Option("referrer", "Referrer", Text(), Mpv.OnNextFile),
                Option("http-header-fields", "Custom request headers", OrderedList(), Mpv.OnNextFile)
                    .Description("Each entry is a complete Header-Name: value field."),
                Option("cookies", "Enable cookies", Toggle(), Mpv.OnNextFile),
                Option("cookies-file", "Cookie file", FilePicker(), Mpv.OnNextFile),
            ]),
            Group("Proxy and timeouts",
            [
                Option("http-proxy", "HTTP proxy address", Text(), Mpv.OnNextFile)
                    .Description("Not passed to the website media extractor automatically; actual protocol support depends on the network backend."),
                Option("network-timeout", "Transfer timeout", Number("s"), Mpv.OnNextFile),
            ]),
            Group("TLS certificates",
            [
                Option("tls-verify", "Verify server certificates", Toggle(), Mpv.OnNextFile),
                Option("tls-ca-file", "Trusted certificate database", FilePicker(), Mpv.OnNextFile),
                Option("tls-cert-file", "Client certificate", FilePicker(), Mpv.OnNextFile),
                Option("tls-key-file", "Client private key", FilePicker(), Mpv.OnNextFile),
            ]),
            Group("Streaming protocols",
            [
                Option("rtsp-transport", "RTSP transport", Choice(), Mpv.OnNextFile),
                Option("hls-bitrate", "HLS target bitrate", FormatValue("no|min|max|bitrate"), Mpv.OnNextFile),
            ]),
            Group("HTTP backend and retries",
            [
                Option("curl-enabled", "Use the libcurl network backend", Toggle(), Mpv.OnNextFile),
                Option("curl-http-version", "HTTP protocol version", Choice(), Mpv.OnNextFile),
                Option("curl-max-redirects", "Maximum redirects", Integer(), Mpv.OnNextFile),
                Option("curl-max-retries", "Maximum retries for recoverable errors", Integer(), Mpv.OnNextFile),
                Option("curl-connect-timeout", "Connection timeout", Number("s"), Mpv.OnNextFile),
            ]),
            Group("HTTP transfer buffering",
            [
                Option("curl-buffer-size", "Network receive ring buffer size", Size(), Mpv.OnNextFile)
                    .Description("A byte buffer for the network thread, separate from the demuxer packet cache."),
                Option("curl-max-request-size", "Maximum size per range request", Size(), Mpv.OnNextFile)
                    .Description("0 disables splitting into ranges; used only for seekable transfers."),
            ]),
        ]),
        Page("cache", "Cache and read-ahead",
        [
            Group("Cache capacity",
            [
                Option("cache", "Cache mode for slow sources", Choice(), Mpv.Live),
                Option("cache-secs", "Target forward cache duration", Number("s"), Mpv.Live),
                Option("demuxer-max-bytes", "Forward packet cache limit", Size(), Mpv.Live),
                Option("demuxer-max-back-bytes", "Backward packet cache limit", Size(), Mpv.Live),
                Option("demuxer-donate-buffer", "Donate forward cache space to the backward cache at the end", Toggle(), Mpv.Live),
                Option("demuxer-readahead-secs", "Regular read-ahead duration", Number("s"), Mpv.Live)
                    .Description("Primarily limits read-ahead for local files; when caching is enabled, cache-secs also applies."),
            ]),
            Group("Buffering waits",
            [
                Option("cache-pause", "Pause when the cache runs out", Toggle(), Mpv.Live),
                Option("cache-pause-wait", "Buffered duration required to resume playback", Number("s"), Mpv.Live),
                Option("cache-pause-initial", "Wait for buffering before playback or after seeking", Toggle(), Mpv.Live),
                Option("demuxer-cache-wait", "Fill the cache before starting playback", Toggle(), Mpv.OnNextFile),
                Option("demuxer-hysteresis-secs", "Remaining duration threshold for resuming read-ahead", Number("s"), Mpv.Live),
                Option("demuxer-hysteresis-bytes", "Remaining size threshold for resuming read-ahead", Size(), Mpv.Live),
            ]),
            Group("Disk cache",
            [
                Option("cache-on-disk", "Cache packet data on disk", Toggle(), Mpv.Live)
                    .Description("Changing this during playback does not move existing cache data; packet metadata remains in memory."),
                Option("demuxer-cache-dir", "Temporary disk cache directory", FolderPicker(), Mpv.OnNextFile),
                Option("demuxer-cache-unlink-files", "When to delete temporary cache files", Choice(), Mpv.OnNextFile),
            ]),
            Group("Seeking and next-entry prefetch",
            [
                Option("demuxer-seekable-cache", "Allow seeking within the cache", Choice(), Mpv.Live),
                Option("force-seekable", "Force the source to be treated as seekable", Toggle(), Mpv.OnNextFile),
                Option("prefetch-playlist", "Open the next playlist entry in advance", Toggle(), Mpv.Live)
                    .Description("Separate from segment prefetch within the current HLS stream; does not support prefetching the next entry through ytdl extraction."),
            ]),
        ]),
        Page("demux", "Format detection and demuxing",
        [
            Group("Detection and reading",
            [
                Option("demuxer", "Force demuxer", Text(), Mpv.OnNextFile),
                Option("demuxer-thread", "Use a separate demuxer thread", Toggle(), Mpv.OnNextFile),
                Option("demuxer-termination-timeout", "Demuxer shutdown timeout", Number("s"), Mpv.OnNextFile),
                Option("stream-buffer-size", "Low-level read buffer size", Size(), Mpv.OnNextFile),
                Option("stream-lavf-o", "FFmpeg stream reading options", KeyValues(), Mpv.OnNextFile),
            ]),
            Group("FFmpeg format probing",
            [
                Option("demuxer-lavf-format", "Force FFmpeg container format", Text(), Mpv.OnNextFile),
                Option("demuxer-lavf-probe-info", "Probe stream information", Choice(), Mpv.OnNextFile),
                Option("demuxer-lavf-probesize", "Format probing byte limit", Size(), Mpv.OnNextFile),
                Option("demuxer-lavf-analyzeduration", "Stream information analysis duration", Number("s"), Mpv.OnNextFile),
                Option("demuxer-lavf-probescore", "Minimum format probing score", Integer(), Mpv.OnNextFile),
                Option("demuxer-lavf-allow-mimetype", "Use MIME type for format probing", Toggle(), Mpv.OnNextFile),
            ]),
            Group("FFmpeg compatibility behavior",
            [
                Option("demuxer-lavf-buffersize", "FFmpeg input buffer size", Size(), Mpv.OnNextFile),
                Option("demuxer-lavf-linearize-timestamps", "Linearize timestamp discontinuities", Choice(), Mpv.OnNextFile),
                Option("demuxer-lavf-hacks", "Enable container compatibility adjustments", Toggle(), Mpv.OnNextFile),
                Option("demuxer-lavf-propagate-opts", "Propagate options to nested FFmpeg inputs", Toggle(), Mpv.OnNextFile),
                Option("demuxer-lavf-o", "FFmpeg demuxer options", KeyValues(), Mpv.OnNextFile),
            ]),
            Group("Matroska containers",
            [
                Option("demuxer-mkv-subtitle-preroll", "Preroll subtitles when seeking", Choice(), Mpv.OnNextFile),
                Option("demuxer-mkv-subtitle-preroll-secs", "Regular subtitle preroll duration", Number("s"), Mpv.OnNextFile),
                Option("demuxer-mkv-subtitle-preroll-secs-index", "Indexed subtitle preroll duration", Number("s"), Mpv.OnNextFile),
                Option("demuxer-mkv-probe-start-time", "Probe the actual start time", Toggle(), Mpv.OnNextFile),
                Option("demuxer-mkv-probe-video-duration", "Probe video duration", Choice(), Mpv.OnNextFile),
                Option("demuxer-mkv-crop-compat", "Use Matroska crop compatibility mode", Toggle(), Mpv.OnNextFile),
            ]),
            Group("Subrandr subtitle containers",
            [
                Option("demuxer-sbr-probesize", "Subtitle format probing size", Integer("bytes"), Mpv.OnNextFile),
            ]),
            Group("Raw audio interpretation",
            [
                Option("demuxer-rawaudio-channels", "Input channel layout", FormatValue("channel count or channel layout"), Mpv.OnNextFile),
                Option("demuxer-rawaudio-rate", "Input sample rate", Integer("Hz"), Mpv.OnNextFile),
                Option("demuxer-rawaudio-format", "Input sample format", Choice(), Mpv.OnNextFile),
            ]),
            Group("Raw video interpretation",
            [
                Option("demuxer-rawvideo-w", "Input frame width", Integer("px"), Mpv.OnNextFile),
                Option("demuxer-rawvideo-h", "Input frame height", Integer("px"), Mpv.OnNextFile),
                Option("demuxer-rawvideo-fps", "Input frame rate", Number("fps"), Mpv.OnNextFile),
                Option("demuxer-rawvideo-format", "Input FourCC format", FormatValue("FourCC|integer"), Mpv.OnNextFile),
                Option("demuxer-rawvideo-mp-format", "Input mpv pixel format", Text(), Mpv.OnNextFile),
                Option("demuxer-rawvideo-codec", "Input video codec", Text(), Mpv.OnNextFile),
                Option("demuxer-rawvideo-size", "Frame data size", Integer("bytes"), Mpv.OnNextFile),
            ]),
            Group("Image sequence interpretation",
            [
                Option("mf-fps", "Image sequence frame rate", Number("fps"), Mpv.OnNextFile),
                Option("mf-type", "Image sequence file format", Text(), Mpv.OnNextFile),
            ]),
        ]),
        Page("discs", "Discs and digital television",
        [
            Group("Navigation menus",
            [
                Option("disc-menu", "Start with the interactive disc menu", Toggle(), Mpv.OnNextFile),
            ]),
            Group("CD audio",
            [
                Option("cdda-device", "CD audio device", FilePicker(), Mpv.OnNextFile),
                Option("cdda-speed", "CD audio reading speed", Integer("x"), Mpv.OnNextFile),
                Option("cdda-paranoia", "CD audio error correction level", Choice("0", "1", "2"), Mpv.OnNextFile),
                Option("cdda-sector-size", "Sectors per read", Integer("sectors"), Mpv.OnNextFile),
                Option("cdda-overlap", "CD audio verification overlap", Integer("sectors"), Mpv.OnNextFile),
                Option("cdda-toc-offset", "CD table of contents sector offset", Integer("sectors"), Mpv.OnNextFile),
                Option("cdda-skip", "Skip unreadable sectors", Toggle(), Mpv.OnNextFile),
                Option("cdda-cdtext", "Read CD-TEXT metadata", Toggle(), Mpv.OnNextFile),
            ]),
            Group("Legacy CD audio range options",
            [
                Option("cdda-span-a", "Legacy CD audio start track", Integer(), Mpv.InspectOnly)
                    .Description("Deprecated; use the #N chapter syntax in the start time."),
                Option("cdda-span-b", "Legacy CD audio end track", Integer(), Mpv.InspectOnly)
                    .Description("Deprecated; use the #N chapter syntax in the end time."),
            ]),
            Group("DVD and DVD-Audio",
            [
                Option("dvd-device", "DVD device, image, or directory", FilePicker(), Mpv.OnNextFile),
                Option("dvd-speed", "DVD reading speed", Integer(), Mpv.OnNextFile),
                Option("dvd-region", "DVD region", FormatValue("auto|1–8"), Mpv.OnNextFile),
                Option("dvd-angle", "DVD angle", Integer(), Mpv.OnNextFile),
                Option("dvda-device", "DVD-Audio device, image, or directory", FilePicker(), Mpv.OnNextFile),
                Option("dvda-page", "DVD-Audio still image page", Integer(), Mpv.OnNextFile),
            ]),
            Group("Blu-ray",
            [
                Option("bluray-device", "Blu-ray device or directory", FilePicker(), Mpv.OnNextFile),
                Option("bluray-angle", "Blu-ray angle", Integer(), Mpv.OnNextFile),
                Option("bluray-region", "Blu-ray region", Choice(), Mpv.OnNextFile),
                Option("bluray-min-title-length", "Minimum title duration", Integer("s"), Mpv.OnNextFile),
                Option("bluray-uo-restriction", "Disc user operation restriction policy", Choice(), Mpv.OnNextFile),
                Option("bluray-key-file", "AACS key database", FilePicker(), Mpv.OnNextFile),
            ]),
            Group("DVB devices and channels",
            [
                Option("dvbin-card", "DVB receiver device index", Integer(), Mpv.OnNextFile),
                Option("dvbin-file", "DVB channel configuration file", FilePicker(), Mpv.OnNextFile),
                Option("dvbin-prog", "DVB channel name", Text(), Mpv.Live),
                Option("dvbin-channel-switch-offset", "DVB channel switching index offset", Integer(), Mpv.Live)
                    .Description("An index offset relative to the initial channel; intended for changing channels in the current session rather than saving as a fixed preference."),
            ]),
            Group("DVB reception behavior",
            [
                Option("dvbin-timeout", "DVB tuning timeout", Number("s"), Mpv.OnNextFile),
                Option("dvbin-full-transponder", "Receive the full transponder", Toggle(), Mpv.OnNextFile),
            ]),
        ]),
    ]);
}
