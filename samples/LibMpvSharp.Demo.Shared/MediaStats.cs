using System.Globalization;

namespace LibMpvSharp.Demo.Shared;

public sealed record MediaStatEntry(string Label, string Value);
public sealed record MediaStatSection(string Title, IReadOnlyList<MediaStatEntry> Entries);

public sealed class MediaStats
{
    public static MediaStats Empty { get; } = new([], [], [], []);
    public IReadOnlyList<MediaStatEntry> File { get; }
    public IReadOnlyList<MediaStatEntry> Video { get; }
    public IReadOnlyList<MediaStatEntry> Audio { get; }
    public IReadOnlyList<MediaStatEntry> Playback { get; }
    public IReadOnlyList<MediaStatSection> Sections { get; }

    private MediaStats(IReadOnlyList<MediaStatEntry> file, IReadOnlyList<MediaStatEntry> video,
        IReadOnlyList<MediaStatEntry> audio, IReadOnlyList<MediaStatEntry> playback)
    {
        (File, Video, Audio, Playback) = (file, video, audio, playback);
        MediaStatSection[] sections = [new("File", file), new("Video", video), new("Audio", audio), new("Playback", playback)];
        Sections = sections.Where(section => section.Entries.Count > 0).ToArray();
    }

    internal static MediaStats Read(MpvClient client)
    {
        string? Text(string name) => client.TryGetPropertyString(name, out var value) ? value : null;
        string? Display(string name) => client.TryGetPropertyOsdString(name, out var value) ? value : null;
        double? Number(string name) =>
            client.TryGetPropertyDouble(name, out var value) && double.IsFinite(value) ? value : null;

        var file = new List<MediaStatEntry>();
        Add(file, "Name", Text("filename"));
        Add(file, "Format", Text("file-format"));
        Add(file, "Size", Display("file-size"));
        if (Number("duration") is { } duration)
            Add(file, "Duration", FormatTime(duration));

        var video = new List<MediaStatEntry>();
        Add(video, "Codec", Text("video-codec"));
        if (Text("video-params/w") is { } width && Text("video-params/h") is { } height)
            Add(video, "Resolution", $"{width} × {height}");
        Add(video, "FPS", Format(Number("container-fps"), "0.###"));
        Add(video, "Filter output FPS", Format(Number("estimated-vf-fps"), "0.###"));
        Add(video, "Bitrate", Display("video-bitrate"));
        Add(video, "Pixel", Text("video-params/pixelformat"));
        Add(video, "HW Pixel", Text("video-params/hw-pixelformat"));
        Add(video, "HWDec", Text("hwdec-current"));
        var color = new[] { Text("video-params/primaries"), Text("video-params/gamma"), Text("video-params/colormatrix") };
        Add(video, "Color", string.Join(" / ", color.Where(value => !string.IsNullOrWhiteSpace(value))));
        Add(video, "VO", Text("current-vo"));

        var audio = new List<MediaStatEntry>();
        Add(audio, "Codec", Text("audio-codec"));
        Add(audio, "Rate", Format(Number("audio-params/samplerate") / 1000, "0.###", " kHz"));
        Add(audio, "Channels", Text("audio-params/hr-channels"));
        Add(audio, "Bitrate", Display("audio-bitrate"));
        Add(audio, "AO", Text("current-ao"));

        var playback = new List<MediaStatEntry>();
        Add(playback, "Speed", Format(Number("speed"), "0.0#", "x"));
        Add(playback, "A-V Sync", Format(Number("avsync") * 1000, "0.#", " ms"));
        Add(playback, "mpv VO drops", Text("frame-drop-count"));
        Add(playback, "Decoder drops", Text("decoder-frame-drop-count"));
        Add(playback, "Cache", Format(Number("demuxer-cache-duration"), "0.##", " s"));
        return new(file, video, audio, playback);
    }

    private static void Add(List<MediaStatEntry> entries, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            entries.Add(new(label, value));
    }

    private static string? Format(double? value, string format, string suffix = "") =>
        value is { } number ? number.ToString(format, CultureInfo.InvariantCulture) + suffix : null;

    internal static string FormatTime(double seconds)
    {
        long total = (long)Math.Max(0, seconds);
        return total >= 3600
            ? FormattableString.Invariant($"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}")
            : FormattableString.Invariant($"{total / 60:00}:{total % 60:00}");
    }
}
