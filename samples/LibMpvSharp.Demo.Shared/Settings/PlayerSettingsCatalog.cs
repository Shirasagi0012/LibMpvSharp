namespace LibMpvSharp.Demo.Shared.Settings;

public static partial class PlayerSettingsCatalog
{
    public static SettingCatalog Catalog { get; } = [
        with("libmpv"),
        Playback(),
        Sources(),
        Video(),
        Audio(),
        Subtitles(),
        Interface(),
        Export(),
        Configuration(),
        Diagnostics()
    ];
}
