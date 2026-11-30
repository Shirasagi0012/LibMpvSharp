using LibMpvSharp.Demo.Shared.Settings;
using static LibMpvSharp.Demo.Shared.Settings.SettingDsl;

namespace LibMpvSharp.Demo.Tests;

public sealed class SettingsCatalogTests
{
    [Fact]
    public void EditorAndBindingMetadataSurviveIndexing()
    {
        var entries = PlayerSettingsCatalog.Catalog.ByKey;
        var volume = Assert.IsType<SettingOption<double>>(entries["volume"].Option);
        Assert.Equal("audio", entries["volume"].Section.Id);
        Assert.Equal(EditorKind.SliderWithNumber, volume.Editor.Kind);
        Assert.Equal("volume-max", volume.Editor.MaximumFrom);
        Assert.Equal(Mpv.Live, Assert.IsType<MpvBinding<double>>(volume.Binding).Mode);
        Assert.Equal(Mpv.BeforeInit, Assert.IsAssignableFrom<IMpvOptionBinding>(entries["config"].Option.Target).Mode);
        Assert.Equal(Mpv.OnNextFile, Assert.IsAssignableFrom<IMpvOptionBinding>(entries["slang"].Option.Target).Mode);
        Assert.Equal("dump-cache", Assert.IsType<CommandBinding<string>>(entries["export.dump-cache"].Option.Target).Command);
        Assert.Equal("profile-cond", Assert.IsType<ProfileFieldBinding<string>>(entries["profile.condition"].Option.Target).Field);
        Assert.Equal("SelectedBackend", Assert.IsType<HostBinding<string>>(entries["player.video-backend"].Option.Target).Target);
        Assert.Contains(entries["aaudio-device-id"].Option.Conditions, condition => condition.Condition == "ao=aaudio");
    }

    [Fact]
    public void InvalidReferencesAndDuplicatePlacementsFailDuringConstruction()
    {
        var option = Option("volume", "Volume", SliderWithNumber("%", "volume-max"), Mpv.Live);
        var limit = Option("volume-max", "Maximum volume", Number("%"), Mpv.Live);
        static SettingCatalog Make(params SettingOption[] options) =>
            [with("test"), Section("audio", "Audio", entries: [Group("Volume", [.. options])])];
        Assert.Throws<ArgumentException>(() => Make(option));
        Assert.Throws<ArgumentException>(() => Make(option, limit, limit));
        Assert.Throws<ArgumentException>(() => Make(option.RelatedTo("missing"), limit));
        Assert.Equal(2, Make(option, limit).ByKey.Count);
    }
}
