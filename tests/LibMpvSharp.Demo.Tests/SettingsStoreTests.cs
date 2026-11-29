using System.Text.Json;
using LibMpvSharp.Demo.Shared;

namespace LibMpvSharp.Demo.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private string SettingsPath => Path.Combine(_directory.FullName, "player.json");

    [Fact]
    public void RoundTripPreservesEverySetting()
    {
        var settings = new PlayerSettings
        {
            Backend = "Software", NativeVo = "gpu", HardwareDecoding = "no", Volume = 83.5, Muted = true,
            Speed = 1.25, LoopFile = true, KeepOpen = false, Deband = true, Interpolation = true,
            Scale = "lanczos", ToneMapping = "st2094-40", VideoSync = "display-resample", AudioPitchCorrection = false,
            ShowStats = true, ShowSettings = true, LastFilePath = "媒体/clip.y4m"
        };
        using var store = new SettingsStore(SettingsPath);
        store.ScheduleSave(settings);
        store.Flush();
        Assert.Equal(settings, store.Load());
        var text = File.ReadAllText(SettingsPath);
        Assert.Contains('\n', text);
        using var document = JsonDocument.Parse(text);
        Assert.Equal("no", document.RootElement.GetProperty("hardwareDecoding").GetString());
        Assert.Single(_directory.GetFiles());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"speed":"fast"}""")]
    [InlineData("""{"scale":null}""")]
    [InlineData("{}")]
    public void MissingCorruptOrEmptySettingsUseDefaults(string? json)
    {
        if (json is not null)
            File.WriteAllText(SettingsPath, json);
        using var store = new SettingsStore(SettingsPath);
        Assert.Equal(new PlayerSettings(), store.Load());
    }

    [Fact]
    public void OlderPartialSettingsKeepDefaultsAndClampNumbers()
    {
        File.WriteAllText(SettingsPath, """{"volume":999,"speed":-1,"unknown":"ignored"}""");
        using var store = new SettingsStore(SettingsPath);
        Assert.Equal(new PlayerSettings { Volume = 130, Speed = 0.25 }, store.Load());
    }

    [Fact]
    public async Task DebounceWritesOnlyAfterEditsSettleAndDisposeFlushesLatestEdit()
    {
        using var store = new SettingsStore(SettingsPath);
        for (var i = 1; i <= 6; i++)
        {
            store.ScheduleSave(new() { Volume = i });
            await Task.Delay(50);
            Assert.False(File.Exists(SettingsPath));
        }
        Assert.True(SpinWait.SpinUntil(() => File.Exists(SettingsPath), TimeSpan.FromSeconds(5)));
        Assert.Equal(6, store.Load().Volume);
        store.ScheduleSave(new() { Volume = 28 });
        Assert.Equal(6, store.Load().Volume);
        store.Dispose();
        Assert.Equal(28, store.Load().Volume);
        Assert.Single(_directory.GetFiles());
    }

    [Fact]
    public void DefaultPathsSeparateTheTwoApplications()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LibMpvSharp", "demo");
        Assert.Equal(Path.Combine(root, "Avalonia.json"), SettingsStore.GetDefaultPath("Avalonia"));
        Assert.Equal(Path.Combine(root, "Wpf.json"), SettingsStore.GetDefaultPath("Wpf"));
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
