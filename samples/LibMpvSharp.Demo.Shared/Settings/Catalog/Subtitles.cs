using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    private static SettingSection Subtitles() => Section("subtitles", "Subtitles", pages:
    [
        Page("tracks", "Tracks and external subtitles",
        [
            Group("Language and automatic selection",
            [
                Option("slang", "Preferred subtitle languages", OrderedList(), Mpv.OnNextFile)
                    .Description("List IETF language tags in priority order, such as zh-Hans, zh-Hant, en."),
                Option("subs-with-matching-audio", "Subtitles when the audio language matches", Choice("yes", "forced", "no"), Mpv.OnNextFile)
                    .Description("yes allows subtitles in the audio language; forced allows only forced subtitles; no prevents automatic selection of subtitles matching the audio language."),
                Option("subs-match-os-language", "Use the system language for subtitles", Toggle(), Mpv.OnNextFile)
                    .EffectiveWhen("slang is empty", "Ignored when preferred subtitle languages are set."),
                Option("subs-fallback", "Fallback when preferred languages are unavailable", Choice("yes", "default", "no"), Mpv.OnNextFile)
                    .Description("default falls back only to tracks marked as default."),
                Option("subs-fallback-forced", "Forced subtitle fallback", Choice("yes", "no", "always"), Mpv.OnNextFile)
                    .Description("always selects only forced subtitles and never falls back to full subtitles; no excludes forced subtitles."),
            ]),
            Group("Primary and secondary subtitles",
            [
                Option("sid", "Primary subtitle track", FormatValue("auto|no|track ID"), Mpv.Live)
                    .Description("no stops subtitle decoding. During playback, the reported value is the active track.")
                    .RelatedTo("slang"),
                Option("secondary-sid", "Secondary subtitle track", FormatValue("auto|no|track ID"), Mpv.Live)
                    .Description("Display another subtitle track, at the top by default. Bitmap subtitles keep their own position and may overlap the primary subtitles."),
                Option("sub-visibility", "Show primary subtitles", Toggle(), Mpv.Live)
                    .Description("Hidden subtitles remain selected and decoded, unlike sid=no."),
                Option("secondary-sub-visibility", "Show secondary subtitles", Toggle(), Mpv.Live),
            ]),
            Group("External subtitles and encoding",
            [
                Option("sub-files", "External subtitle files", FileList(), Mpv.OnNextFile),
                Option("sub-auto", "Automatically load matching subtitles", Choice("no", "exact", "fuzzy", "all"), Mpv.OnNextFile),
                Option("sub-auto-exts", "Subtitle extensions to match", OrderedList(), Mpv.OnNextFile),
                Option("sub-file-paths", "Subtitle search directories", FileList(), Mpv.OnNextFile)
                    .Description("List directories in search order. Relative paths are resolved against the media file."),
                Option("sub-codepage", "Subtitle character encoding", Text(), Mpv.OnNextFile)
                    .Description("Set an encoding detection policy or an explicit encoding. Formats with a declared encoding and some embedded subtitles always use UTF-8."),
            ]),
        ]),
        Page("layout", "Position and scale",
        [
            Group("Position and margins",
            [
                Option("sub-pos", "Primary subtitle vertical position", Slider(0, 150, 1, "%"), Mpv.Live)
                    .Description("100 is the original position. Values above 100 may clip text. Prefer sub-margin-y for persistent margin adjustments.")
                    .RelatedTo("sub-margin-y"),
                Option("secondary-sub-pos", "Secondary subtitle vertical position", Slider(0, 150, 1, "%"), Mpv.Live),
                Option("sub-margin-x", "Horizontal margin", Integer("scaled px"), Mpv.Live),
                Option("sub-margin-y", "Vertical margin", Integer("scaled px"), Mpv.Live),
                Option("sub-margin-y-offset", "Dynamic player UI offset", Integer("scaled px"), Mpv.HostManaged)
                    .Description("Add a vertical offset to avoid player controls. Use sub-margin-y for persistent preferences.")
                    .RelatedTo("sub-margin-y"),
                Option("sub-align-x", "Horizontal alignment", Choice("left", "center", "right"), Mpv.Live)
                    .Description("Affects plain text subtitles. Does not directly alter ASS subtitles retaining script styling or bitmap subtitles."),
                Option("sub-align-y", "Vertical alignment", Choice("top", "center", "bottom"), Mpv.Live),
                Option("sub-justify", "Multiline text justification", Choice("auto", "left", "center", "right"), Mpv.Live),
                Option("sub-use-margins", "Allow subtitles in black bars", Toggle(), Mpv.Live)
                    .Description("Applies to plain text and ASS subtitles with sufficient style overrides. Subtitles blended directly into video are restricted to the video area.")
                    .RelatedTo("blend-subtitles"),
            ]),
            Group("Font scaling reference",
            [
                Option("sub-scale", "Primary subtitle scale", Number("x"), Mpv.Live)
                    .Description("Also affects ASS and may change script layout. The base font size for plain text is set by sub-font-size.")
                    .RelatedTo("sub-font-size"),
                Option("secondary-sub-scale", "Secondary subtitle scale", Number("x"), Mpv.Live),
                Option("sub-scale-by-window", "Scale fonts with display size", Toggle(), Mpv.Live)
                    .Description("When disabled, the font size stays fixed. Disabling both this and sub-scale-with-window is not meaningful.")
                    .RelatedTo("sub-scale-with-window"),
                Option("sub-scale-with-window", "Use window size as the font reference", Toggle(), Mpv.Live)
                    .Description("Use the window size when enabled, or the video size when disabled. Applies only when size-based scaling is enabled.")
                    .RelatedTo("sub-scale-by-window"),
                Option("sub-scale-signs", "Also scale typeset signs", Toggle(), Mpv.Live)
                    .Description("Uses a heuristic to distinguish dialogue from typeset signs; recognition is not always accurate."),
            ]),
        ]),
        Page("text", "Text styling",
        [
            Group("Font and typography",
            [
                Option("sub-font", "Subtitle font", Text(), Mpv.Live)
                    .Description("Default font for text without an explicit font. ASS overrides depend on the script styling policy.")
                    .RelatedTo("sub-ass-override"),
                Option("sub-font-size", "Base font size", Number("scaled px"), Mpv.Live)
                    .Description("Scaled pixels use a display height of 720 pixels as the reference and follow the subtitle scaling policy."),
                Option("sub-bold", "Bold", Toggle(), Mpv.Live),
                Option("sub-italic", "Italic", Toggle(), Mpv.Live),
                Option("sub-spacing", "Character spacing", Number("scaled px"), Mpv.Live),
                Option("sub-line-spacing", "Additional line spacing", Number("scaled px"), Mpv.Live),
                Option("sub-hinting", "Font hinting", Choice("none", "light", "normal", "native"), Mpv.Live),
                Option("sub-shaper", "Text shaping engine", Choice("simple", "complex"), Mpv.Live)
                    .Description("complex supports complex text shaping."),
            ]),
            Group("Text, outline and background",
            [
                Option("sub-color", "Text color", Color(), Mpv.Live),
                Option("sub-outline-color", "Outline color", Color(), Mpv.Live),
                Option("sub-outline-size", "Outline width", Number("scaled px"), Mpv.Live),
                Option("sub-back-color", "Shadow or background color", Color(), Mpv.Live),
                Option("sub-border-style", "Subtitle border style", Choice("outline-and-shadow", "opaque-box", "background-box"), Mpv.Live)
                    .Description("Choose an outline and shadow, a tight box for each line, or a background box around all lines."),
                Option("sub-shadow-offset", "Shadow offset or background padding", Number("scaled px"), Mpv.Live),
                Option("sub-blur", "Font edge blur", Slider(0, 20, 0.1), Mpv.Live),
            ]),
            Group("Font resources",
            [
                Option("sub-font-provider", "System font provider", Choice("auto", "none", "fontconfig"), Mpv.Live)
                    .Description("auto uses the platform font backend; fontconfig requires build support; none disables system fonts."),
                Option("sub-fonts-dir", "Additional font directory", FolderPicker(), Mpv.Live),
                Option("embeddedfonts", "Use embedded fonts", Toggle(), Mpv.Live)
                    .Description("Use fonts embedded in Matroska or ASS. Changes reinitialize subtitle rendering."),
            ]),
        ]),
        Page("ass", "Script styling and compatibility",
        [
            Group("ASS style policy",
            [
                Option("sub-ass-override", "Primary subtitle style override", Choice("no", "yes", "scale", "force", "strip"), Mpv.Live)
                    .Description("no preserves the script; yes applies ASS overrides; scale also allows font scaling; force applies plain subtitle styling; strip removes script styling."),
                Option("secondary-sub-ass-override", "Secondary subtitle style override", Choice("no", "yes", "scale", "force", "strip"), Mpv.Live)
                    .Description("Secondary subtitles default to strip. Only some settings are independent; fonts and colors use shared settings."),
                Option("sub-ass-style-overrides", "ASS style and script field overrides", OrderedList(), Mpv.Live)
                    .Description("Use [Style.]Param=Value for each entry, such as Default.FontName=Arial. May alter the original layout."),
                Option("sub-ass-styles", "ASS style file", FilePicker(), Mpv.Live),
                Option("sub-ass-scale-with-window", "Scale ASS fonts with the window", Toggle(), Mpv.Live)
                    .Description("May break script layouts designed for the video dimensions."),
                Option("sub-ass-force-margins", "Allow ASS subtitles in black bars", Toggle(), Mpv.Live)
                    .RelatedTo("blend-subtitles"),
                Option("sub-ass-justify", "Apply multiline justification to ASS", Toggle(), Mpv.Live)
                    .EffectiveWhen("sub-ass-override != no", "Apply the justification selected by sub-justify.")
                    .RelatedTo("sub-justify"),
                Option("sub-ass", "Native ASS rendering (legacy)", Toggle(), Mpv.Live)
                    .Description("Still available in the native library, but deprecated in the manual. New configurations should use sub-ass-override=strip.")
                    .RelatedTo("sub-ass-override"),
            ]),
            Group("Script geometry and compatibility",
            [
                Option("sub-ass-use-video-data", "Video geometry passed to ASS", Choice("none", "aspect-ratio", "all"), Mpv.Live)
                    .Description("all preserves standard ASS behavior. Other values can repair broken scripts per file, but may alter rotation, blur and other effects."),
                Option("sub-ass-video-aspect-override", "Aspect ratio passed to ASS", FormatValue("no|ratio|width:height"), Mpv.Live)
                    .EffectiveWhen("sub-ass-use-video-data != none", "Has no effect when video geometry is not passed to ASS."),
                Option("sub-ass-vsfilter-color-compat", "VSFilter color compatibility", Choice("basic", "full", "force-601", "no"), Mpv.Live)
                    .Description("Emulate historical VSFilter color conversion. Independent of the ASS style override policy."),
                Option("sub-vsfilter-bidi-compat", "VSFilter bidirectional text compatibility", Toggle(), Mpv.Live)
                    .Description("Applies only to plain text subtitles. Changes bidirectional text detection and some line-wrapping behavior."),
            ]),
        ]),
        Page("timing", "Timing and content",
        [
            Group("Delay and time scale",
            [
                Option("sub-delay", "Primary subtitle delay", Number("s"), Mpv.Live)
                    .Description("Negative values display subtitles earlier."),
                Option("secondary-sub-delay", "Secondary subtitle delay", Number("s"), Mpv.Live),
                Option("sub-speed", "Subtitle time multiplier", Number("x"), Mpv.Live)
                    .Description("Multiply text subtitle timestamps to correct time-scale differences between subtitles and video."),
                Option("sub-fps", "Subtitle file frame rate", Number("fps"), Mpv.Live)
                    .Description("0 uses the video frame rate. Affects text subtitles only; the timing effect depends on whether the format is frame-based or time-based."),
                Option("sub-past-video-end", "Update subtitles after video ends", Toggle(), Mpv.Live)
                    .Description("Continue updating from audio timestamps instead of retaining the last video frame's subtitles."),
            ]),
            Group("Timing correction",
            [
                Option("sub-stretch-durations", "Extend subtitles until the next event", Toggle(), Mpv.Live)
                    .Description("Text subtitles only. Can repair zero-duration events and similar issues."),
                Option("sub-fix-timing", "Correct small gaps and overlaps", Toggle(), Mpv.Live),
                Option("sub-fix-timing-threshold", "Timing correction threshold", Integer("ms"), Mpv.Live)
                    .EffectiveWhen("sub-fix-timing == yes", "Correct gaps between adjacent events when they are below this threshold."),
                Option("sub-fix-timing-keep", "Minimum event duration for correction", Integer("ms"), Mpv.Live)
                    .EffectiveWhen("sub-fix-timing == yes", "Leave events shorter than this duration unchanged."),
                Option("sub-clear-on-seek", "Clear subtitle deduplication on seek", Toggle(), Mpv.Live)
                    .Description("Repairs broken Matroska ASS subtitles with duplicate ReadOrder values. May break otherwise valid subtitles."),
            ]),
            Group("Forced events and broadcast subtitles",
            [
                Option("sub-forced-events-only", "Show only forced subtitle events", Toggle(), Mpv.Live)
                    .Description("Applies to bitmap formats with forced-event flags, such as DVD and PGS. Enabling this for text subtitles prevents them from displaying."),
                Option("sub-create-cc-track", "Create closed-caption tracks in advance", Toggle(), Mpv.OnNextFile)
                    .Description("Expose ATSC A53/eia_608 tracks before playback for track selection. The track is empty when the video has no closed captions."),
                Option("teletext-page", "Teletext page", Integer(), Mpv.Live)
                    .Description("0 or -1 matches all pages; 1 through 999 selects a page. Requires FFmpeg Teletext support."),
            ]),
            Group("SDH text filtering",
            [
                Option("sub-filter-sdh", "Filter hearing-impaired annotations", Toggle(), Mpv.Live)
                    .Description("Remove speaker labels and enclosed annotations. Intended mainly for English subtitles, but may affect other languages."),
                Option("sub-filter-sdh-harder", "Apply more aggressive SDH filtering", Toggle(), Mpv.Live)
                    .EffectiveWhen("sub-filter-sdh == yes", "Also process lowercase text and a wider range of annotations."),
                Option("sub-filter-sdh-enclosures", "Enclosing character pairs", OrderedList(), Mpv.Live)
                    .EffectiveWhen("sub-filter-sdh == yes", "Each entry contains a pair of opening and closing characters."),
            ]),
            Group("Regular expression filtering",
            [
                Option("sub-filter-regex", "POSIX regex filters", OrderedList(), Mpv.Live)
                    .Description("Match rules in order and discard matching subtitle events. Text subtitles only; requires POSIX regex support in the build."),
                Option("sub-filter-jsre", "JavaScript regex filters", OrderedList(), Mpv.Live)
                    .Description("Use JavaScript regular expressions with the same regex control options. Requires JavaScript support."),
                Option("sub-filter-regex-enable", "Enable regex filtering", Toggle(), Mpv.Live),
                Option("sub-filter-regex-plain", "Convert to plain text before matching", Toggle(), Mpv.Live)
                    .Description("Strip ASS tags and apply directives such as line breaks before matching."),
                Option("sub-filter-regex-warn", "Log filtered subtitles as warnings", Toggle(), Mpv.Live),
            ]),
        ]),
        Page("bitmap", "Bitmap subtitles",
        [
            Group("Geometry and canvas",
            [
                Option("stretch-dvd-subs", "Correct DVD subtitle pixel aspect ratio", Toggle(), Mpv.Live)
                    .Description("For some incorrectly authored DVDs. May misalign translated signs and other positioned content."),
                Option("stretch-image-subs-to-screen", "Stretch bitmap subtitles to the display", Toggle(), Mpv.Live)
                    .Description("Ignore video margins and stretch the subtitle image. May distort the original proportions."),
                Option("image-subs-video-resolution", "Use video resolution for the subtitle canvas", Toggle(), Mpv.Live)
                    .Description("Can repair subtitles that retain their original resolution after the video was transcoded."),
            ]),
            Group("Image processing",
            [
                Option("sub-gauss", "Bitmap subtitle Gaussian blur", Slider(0, 3, 0.1), Mpv.Live)
                    .Description("Bitmap subtitles only. Nonzero values enable software subtitle scaling and may increase processing cost."),
                Option("sub-gray", "Convert bitmap subtitles to grayscale", Toggle(), Mpv.Live),
            ]),
        ]),
        Page("rendering", "Compositing and rendering",
        [
            Group("Demuxing and decoding",
            [
                Option("sub-demuxer", "External subtitle demuxer", Text(), Mpv.OnNextFile)
                    .Description("Force the named demuxer for external subtitles."),
                Option("sub-lavc-o", "FFmpeg subtitle decoder options", KeyValues(), Mpv.Live)
                    .Description("AVOptions passed to libavcodec. Changes reinitialize subtitle decoding."),
            ]),
            Group("Glyph and event caches",
            [
                Option("sub-glyph-limit", "Maximum cached glyphs", Integer("glyphs"), Mpv.Live)
                    .Description("0 uses the libass default."),
                Option("sub-bitmap-max-size", "Maximum bitmap cache size", Integer("MB"), Mpv.Live)
                    .Description("0 uses the libass default."),
                Option("sub-ass-prune-delay", "Expired subtitle event retention", Number("s"), Mpv.Live)
                    .Description("-1 disables pruning; 0 prunes events as soon as they leave the screen. Pruned events may be unavailable for subtitle seeking or reverse playback."),
            ]),
            Group("Video compositing stage",
            [
                Option("blend-subtitles", "Blend subtitles into the video", Choice("yes", "video", "no"), Mpv.Live)
                    .Description("Subtitles can participate in video interpolation, color management and shaders, but cannot occupy black bars outside the video. video renders subtitles at the original video resolution.")
                    .RelatedTo("sub-hdr-peak"),
            ]),
        ]),
    ]);
}
