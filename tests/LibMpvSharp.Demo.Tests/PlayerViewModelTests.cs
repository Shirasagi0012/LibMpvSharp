using System.Collections.Concurrent;
using System.Diagnostics;
using LibMpvSharp.Demo.Shared;
using LibMpvSharp.Demo.Shared.Settings;

namespace LibMpvSharp.Demo.Tests;

public sealed class PlayerViewModelTests : IDisposable
{
    private enum TestBackend { Auto, Software, NativeWindow }

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private readonly TestDispatcher _ui = new();
    private readonly PlayerViewModel<TestBackend> _player;
    private string Clip => Path.Combine(_directory.FullName, "test clip.y4m");
    private string SettingsPath => Path.Combine(_directory.FullName, "player.json");

    public PlayerViewModelTests()
    {
        using (var file = File.Create(Clip))
        {
            file.Write("YUV4MPEG2 W64 H48 F25:1 Ip A1:1 C420jpeg\n"u8);
            var pixels = new byte[64 * 48 * 3 / 2];
            for (var i = 0; i < 200; i++)
            {
                Array.Fill(pixels, (byte)i);
                file.Write("FRAME\n"u8);
                file.Write(pixels);
            }
        }

        _player = new(_ui, new FilePicker(Clip), new(SettingsPath), client =>
        {
            client.SetOption("vo", "null");
            client.SetOption("ao", "null");
        });
    }

    [Fact]
    public void DisposeCanBeRetriedAfterTheViewReleasesItsRenderer()
    {
        using (var renderer = _player.Player.CreateSoftwareRenderContext())
        {
            Assert.Throws<InvalidOperationException>(_player.Dispose);
            Assert.False(_player.Client.IsDisposed);
            _player.Volume = 63;
            Assert.Equal(63.0, _player.Client.GetPropertyDouble("volume"), precision: 3);
        }

        _player.Dispose();
        Assert.True(_player.Player.IsDisposed);
        using var settings = new SettingsStore(SettingsPath);
        Assert.Equal("63", settings.Load().Mpv["volume"]);
    }

    [Fact]
    public void PickerQueuesLatestPathUntilReadyAndReportsRealMedia()
    {
        _player.LoadFileCommand.Execute("superseded.y4m");
        _player.OpenFileCommand.Execute(null);
        Assert.Null(_player.LastFilePath);
        Assert.True(_player.Client.GetPropertyBool("idle-active"));
        _player.NotifyViewReadyCommand.Execute(null);
        Until(() => _player.HasMedia && _player.IsSeekable && !_player.IsIdle && _player.Duration > 0 && _player.FileName != null);
        Assert.Equal(Clip, _player.LastFilePath);
        Assert.Equal("test clip.y4m", _player.WindowTitle);
        Assert.Equal("00:08", _player.DurationText);
        _player.Volume = 37;
        _player.Muted = true;
        _player.Speed = 1.5;
        _player.BeginSeek();
        _player.UpdateSeekPosition(3);
        _player.Client.Command("stop");
        Until(() => !_player.HasMedia && _player.IsIdle && !_player.IsSeeking && !_player.IsSeekable && _player.Duration == 0 &&
            _player.Position == 0 && _player.FileName == null && _player.MediaTitle == null);
        Assert.Equal("LibMpvSharp", _player.WindowTitle);
        Assert.Equal(37, _player.Volume);
        Assert.True(_player.Muted);
        Assert.Equal(1.5, _player.Speed);
    }

    [Fact]
    public void DragIsIsolatedFromTimeUpdatesAndPreservesPlayingOrPausedState()
    {
        Play();
        _player.BeginSeek();
        _player.UpdateSeekPosition(3);
        double start = _player.Client.GetPropertyDouble("time-pos");
        Until(() => _player.Client.GetPropertyDouble("time-pos") > start + 0.2);
        Assert.True(_player.IsSeeking);
        Assert.Equal(3, _player.Position);
        Assert.Equal("00:03", _player.PositionText);
        _player.EndSeek(4);
        Assert.False(_player.IsSeeking);
        Until(() => _player.Position is > 4 and < 5);
        Assert.False(_player.IsPaused);

        _player.TogglePlayPauseCommand.Execute(null);
        Until(() => _player.IsPaused);
        _player.BeginSeek();
        _player.UpdateSeekPosition(99);
        Assert.Equal(_player.Duration, _player.Position);
        _player.EndSeek(2);
        Until(() => Math.Abs(_player.Client.GetPropertyDouble("time-pos") - 2) < 0.05);
        Assert.True(_player.Client.GetPropertyBool("pause"));
        _player.SeekRelativeCommand.Execute(1.0);
        Until(() => _player.Position is > 2.9 and < 3.1);
    }

    [Fact]
    public void PausedFrameCommandsMoveOneFrameInEachDirection()
    {
        Play();
        _player.TogglePlayPause();
        Until(() => _player.IsPaused);
        _player.BeginSeek();
        _player.EndSeek(1);
        Until(() => Math.Abs(_player.Client.GetPropertyDouble("time-pos") - 1) < 0.001);

        _player.StepForwardCommand.Execute(null);
        Until(() => Math.Abs(_player.Position - 1.04) < 0.001);
        _player.StepBackwardCommand.Execute(null);
        Until(() => Math.Abs(_player.Position - 1) < 0.001);
        Assert.True(_player.Client.GetPropertyBool("pause"));
    }

    [Fact]
    public void PlayAtEofRestartsFromTheBeginning()
    {
        Apply("keep-open", "yes");
        Play();
        _player.BeginSeek();
        _player.EndSeek(7.8);
        Until(() => _player.IsAtEof && _player.IsPaused);
        _player.TogglePlayPauseCommand.Execute(null);
        Until(() => !_player.IsAtEof && !_player.IsPaused && _player.Position is > 0 and < 1);
        Assert.True(_player.HasMedia);
    }

    [Fact]
    public void SettingsAndToolbarShareExplicitPreferencesWhileObservationsOnlyUpdateBindings()
    {
        Play();
        Apply("player.video-backend", "Software");
        Apply("vo", "gpu");
        _player.SetSpeedCommand.Execute(1.25);
        _player.AdjustVolumeCommand.Execute(50.0);
        _player.ToggleMuteCommand.Execute(null);
        Apply("deband", "yes");
        Apply("loop-file", "inf");
        Apply("scale", "lanczos");
        Assert.Equal("auto", _player.Client.GetPropertyString("tone-mapping"));
        Apply("tone-mapping", "st2094-40");
        Apply("hwdec", "no");
        Apply("interpolation", "yes");
        Apply("video-sync", "display-resample");
        Apply("audio-pitch-correction", "no");
        Apply("keep-open", "no");
        var client = _player.Client;
        Assert.Equal("1.25x", _player.SpeedText);
        Assert.Equal(1.25, client.GetPropertyDouble("speed"));
        Assert.Equal(_player.VolumeMaximum, client.GetPropertyDouble("volume"));
        Assert.True(client.GetPropertyBool("mute"));
        Assert.True(client.GetPropertyBool("deband"));
        Assert.Equal("inf", client.GetPropertyString("loop-file"));
        Assert.Equal("lanczos", client.GetPropertyString("scale"));
        Assert.Equal("st2094-40", client.GetPropertyString("tone-mapping"));
        Assert.Equal("no", client.GetPropertyString("hwdec"));
        Assert.True(client.GetPropertyBool("interpolation"));
        Assert.Equal("display-resample", client.GetPropertyString("video-sync"));
        Assert.False(client.GetPropertyBool("audio-pitch-correction"));
        Assert.Equal("no", client.GetPropertyString("keep-open"));

        client.SetProperty("volume", 42.0);
        client.SetProperty("speed", 0.5);
        client.SetProperty("mute", false);
        Until(() => _player.Volume == 42 && _player.Speed == 0.5 && !_player.Muted);
        _player.Dispose();
        using var saved = new SettingsStore(SettingsPath);
        var settings = saved.Load();
        Assert.Equal("Software", settings.Host.Backend);
        Assert.Equal("gpu", settings.Host.NativeVo);
        Assert.Equal(_player.VolumeMaximum.ToString(), settings.Mpv["volume"]);
        Assert.Equal("1.25", settings.Mpv["speed"]);
        Assert.Equal("inf", settings.Mpv["loop-file"]);
        Assert.Equal("st2094-40", settings.Mpv["tone-mapping"]);
        Assert.Equal(Clip, settings.Host.LastFilePath);
    }

    [Fact]
    public void StartupAppliesSavedOptionsBeforeTheFirstFile()
    {
        var store = new SettingsStore(SettingsPath);
        File.WriteAllText(SettingsPath, """
            {"backend":"UnknownBackend","nativeVo":"gpu","volume":77,"speed":1.5,"muted":true,"keepOpen":false,
             "loopFile":true,"scale":"lanczos","deband":true,"hardwareDecoding":"no","toneMapping":"bt.2390"}
            """);
        using var reopened = new PlayerViewModel<TestBackend>(_ui, new FilePicker(Clip), store);
        Assert.Equal(TestBackend.Auto, reopened.SelectedBackend);
        Assert.Equal("gpu", reopened.NativeVo);
        var client = reopened.Client;
        Assert.Equal("libmpv", client.GetPropertyString("options/vo"));
        Assert.Equal("bt.2390", client.GetPropertyString("tone-mapping"));
        Assert.Equal(77, client.GetPropertyDouble("volume"));
        Assert.Equal(1.5, client.GetPropertyDouble("speed"));
        Assert.True(client.GetPropertyBool("mute"));
        Assert.Equal("no", client.GetPropertyString("keep-open"));
        Assert.Equal("inf", client.GetPropertyString("loop-file"));
        Assert.Equal("lanczos", client.GetPropertyString("scale"));
        Assert.True(client.GetPropertyBool("deband"));
        Assert.Equal("no", client.GetPropertyString("hwdec"));
    }

    [Fact]
    public void ResetRemovesOnlyTheExplicitPreferenceAndRestoresTheInheritedVolume()
    {
        var inherited = _player.Volume;
        _player.Muted = true;
        _player.Volume = 3;
        Apply("tone-mapping", "spline");
        _player.Settings.Reset(Option("tone-mapping"));
        Assert.Equal("auto", _player.Client.GetPropertyString("tone-mapping"));
        _player.Settings.Reset(Option("volume"));
        Assert.Equal(inherited, _player.Client.GetPropertyDouble("volume"));
        _player.Dispose();
        using var saved = new SettingsStore(SettingsPath);
        Assert.Equal("yes", saved.Load().Mpv["mute"]);
        Assert.False(saved.Load().Mpv.ContainsKey("volume"));
        Assert.False(saved.Load().Mpv.ContainsKey("tone-mapping"));
    }

    [Fact]
    public void CollapsingAGroupPreservesSiblingEditorsAndPendingEdits()
    {
        using var browser = new SettingsBrowser(_player.Settings);
        var page = browser.Sections.Single(s => s.Title == "Audio").Pages.Single(p => p.Title == "Volume and loudness");
        browser.Navigate(page);
        var group = browser.Rows.OfType<SettingsGroupHeader>().Single(g => g.Title == "Volume and gain");
        var volume = group.Rows.Single(r => r.Option.Key == "volume");
        var maximum = group.Rows.Single(r => r.Option.Key == "volume-max");
        volume.Activate();
        maximum.Activate();
        volume.Draft = "45";
        maximum.Draft = "120";

        group.ToggleCommand.Execute(null);
        Assert.DoesNotContain(volume, browser.Rows);
        Assert.Contains(browser.Rows.OfType<SettingRow>(), r => r.Option.Key == "replaygain");
        browser.Search = "volume";
        browser.Search = null;
        Assert.DoesNotContain(volume, browser.Rows);
        browser.Rows.OfType<SettingsGroupHeader>().First().ToggleCommand.Execute(null);

        Assert.Contains(volume, browser.Rows);
        Assert.Equal("45", volume.Draft);
        Assert.Equal("120", maximum.Draft);
        maximum.ApplyCommand.Execute(null);
        Assert.Equal("45", volume.Draft);
        Assert.False(_player.Settings.Preferences.Mpv.ContainsKey("volume"));
    }

    [Fact]
    public void SearchKeepsDraftsAndRejectedChangesOutOfPreferences()
    {
        using var browser = new SettingsBrowser(_player.Settings) { Search = "--volume" };
        var volume = browser.Rows.OfType<SettingRow>().Single(r => r.Option.Key == "volume");
        volume.Activate();
        volume.Draft = "not a number";
        browser.Search = "config-dir";
        var directory = Assert.Single(browser.Rows.OfType<SettingRow>());
        directory.Activate();
        directory.Draft = _directory.FullName;
        directory.ApplyCommand.Execute(null);
        browser.Search = "volume";
        Assert.Contains(volume, browser.Rows);
        Assert.Equal("not a number", volume.Draft);
        volume.ApplyCommand.Execute(null);
        Assert.Contains("finite number", volume.Feedback);
        Assert.False(_player.Settings.Preferences.Mpv.ContainsKey("volume"));
        volume.Draft = "47";
        volume.ApplyCommand.Execute(null);
        Assert.Equal(47, _player.Volume);
        browser.Search = "version";
        Assert.Contains(browser.Rows.OfType<SettingRow>(), l => l.Option.Key == "version");
        _player.Dispose();
        using var reopened = new PlayerViewModel<TestBackend>(_ui, new FilePicker(Clip), new(SettingsPath));
        Assert.Equal(47, reopened.Volume);
        Assert.Equal(_directory.FullName, reopened.Client.GetPropertyString("options/config-dir"));
    }

    [Fact]
    public void NextFileEditsReachAutomaticPlaylistTransitionsAndResetAfterTheFile()
    {
        Play();
        Apply("slang", "eng\njpn");
        var client = _player.Client;
        Assert.DoesNotContain("jpn", client.GetPropertyString("options/slang"));
        client.Command("loadfile", Clip, "append");
        client.Command("seek", "100", "absolute");
        Until(() => client.GetPropertyString("options/slang") == "eng,jpn");
        _player.Settings.Reset(Option("slang"));
        client.Command("stop");
        Until(() => client.GetPropertyString("options/slang") != "eng,jpn");
    }

    [Fact]
    public void CollectionEditorPreservesOrderAndLiteralCommasAcrossFileLoad()
    {
        using var browser = new SettingsBrowser(_player.Settings) { Search = "http-header-fields" };
        var editor = Assert.Single(browser.Rows.OfType<SettingRow>());
        editor.Activate();
        editor.EntryValue = "X-One: hello, world";
        editor.AddEntryCommand.Execute(null);
        editor.EntryValue = "X-Two: two";
        editor.AddEntryCommand.Execute(null);
        editor.MoveUpCommand.Execute(null);
        editor.ApplyCommand.Execute(null);
        Play();
        var entries = _player.Client.GetPropertyNode("options/http-header-fields").AsArray();
        Assert.Equal(["X-Two: two", "X-One: hello, world"], entries.Select(n => n.AsString()));

        Apply("script-opts", "demo-message=a,b=c\ndemo-message=final");
        Assert.Equal("final", _player.Client.GetPropertyNode("options/script-opts").AsMap()["demo-message"].AsString());
        Assert.Contains("a,b=c", _player.Settings.Preferences.Mpv["script-opts"]);
        Apply("audio-spdif", "ac3\ndts");
        Assert.Equal("ac3,dts", _player.Client.GetPropertyString("options/audio-spdif"));
    }

    [Fact]
    public void DeviceFailurePreservesTheLastExplicitChoice()
    {
        var device = Option("audio-device");
        Assert.Contains("auto", _player.Settings.Read(device).Choices);
        Apply("audio-device", "auto");
        Assert.Throws<FormatException>(() => Apply("audio-device", "missing-test-device"));
        Assert.Equal("auto", _player.Settings.Preferences.Mpv["audio-device"]);
    }

    [Fact]
    public async Task StreamDumpUsesAnIsolatedJobAndLeavesPlaybackPreferencesAlone()
    {
        Play();
        var output = Path.Combine(_directory.FullName, "dump.y4m");
        Apply("stream-dump", output);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await _player.Settings.RunExportAsync(timeout.Token);
        Assert.Equal(File.ReadAllBytes(Clip), File.ReadAllBytes(output));
        Assert.False(_player.Settings.Preferences.Mpv.ContainsKey("stream-dump"));
        Assert.Equal(Clip, _player.Client.GetPropertyString("path"));
    }

    private static SettingOption Option(string key) => PlayerSettingsCatalog.Catalog.ByKey[key].Option;
    private void Apply(string key, string value) => _player.Settings.Apply(Option(key), value);

    [Fact]
    public void StatsPollOnlyWhenVisibleWithMediaAndReportDecodedVideo()
    {
        int refreshes = 0;
        bool allOnUiThread = true;
        _player.PropertyChanged += (_, change) =>
        {
            allOnUiThread &= _ui.CheckAccess();
            if (change.PropertyName == nameof(_player.Stats))
                refreshes++;
        };
        _player.ToggleStatsCommand.Execute(null);
        Assert.Same(MediaStats.Empty, _player.Stats);
        Play();
        Until(() => _player.Stats.Video.Any(entry => entry.Label == "Resolution"));
        Assert.Contains(new("Resolution", "64 × 48"), _player.Stats.Video);
        Assert.Contains(new("FPS", "25"), _player.Stats.Video);
        Assert.Contains(new("VO", "null"), _player.Stats.Video);
        Assert.Contains(new("Name", "test clip.y4m"), _player.Stats.File);
        Assert.Contains(_player.Stats.File, entry => entry is { Label: "Size", Value.Length: > 0 });
        Assert.Empty(_player.Stats.Audio);
        Assert.Contains(new("Speed", "1.0x"), _player.Stats.Playback);
        Assert.Contains(_player.Stats.Playback, entry => entry.Label == "mpv VO drops");
        Until(() => _player.Stats.Video.Contains(new MediaStatEntry("Filter output FPS", "25")));
        int before = refreshes;
        Until(() => refreshes >= before + 2);

        _player.ToggleStats();
        before = refreshes;
        _ui.PumpFor(TimeSpan.FromMilliseconds(600));
        Assert.Equal(before, refreshes);
        _player.ToggleStats();
        _player.Client.Command("stop");
        Until(() => !_player.HasMedia && _player.IsIdle);
        before = refreshes;
        _ui.PumpFor(TimeSpan.FromMilliseconds(600));
        Assert.Equal(before, refreshes);
        Assert.Same(MediaStats.Empty, _player.Stats);
        Assert.True(allOnUiThread);
    }

    [Fact]
    public void AudioFileReportsCodecSampleRateChannelsAndOutput()
    {
        var path = Path.Combine(_directory.FullName, "stereo.wav");
        using (var file = new BinaryWriter(File.Create(path)))
        {
            const int sampleRate = 48000, bytesPerFrame = 4, dataLength = sampleRate * bytesPerFrame;
            file.Write("RIFF"u8);
            file.Write(36 + dataLength);
            file.Write("WAVEfmt "u8);
            file.Write(16);
            file.Write((short)1);
            file.Write((short)2);
            file.Write(sampleRate);
            file.Write(sampleRate * bytesPerFrame);
            file.Write((short)bytesPerFrame);
            file.Write((short)16);
            file.Write("data"u8);
            file.Write(dataLength);
            file.Write(new byte[dataLength]);
        }
        _player.ShowStats = true;
        _player.NotifyViewReady();
        _player.LoadFile(path);
        Until(() => _player.Stats.Audio.Any(entry => entry.Label == "AO"));
        Assert.Contains(_player.Stats.Audio, entry => entry is { Label: "Codec", Value.Length: > 0 });
        Assert.Contains(new("Rate", "48 kHz"), _player.Stats.Audio);
        Assert.Contains(new("Channels", "stereo"), _player.Stats.Audio);
        Assert.Contains(new("AO", "null"), _player.Stats.Audio);
    }

    private void Play()
    {
        _player.NotifyViewReady();
        _player.LoadFile(Clip);
        Until(() => _player.HasMedia && _player.IsSeekable && !_player.IsPaused && _player.Position > 0);
    }

    private void Until(Func<bool> condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        var watch = Stopwatch.StartNew();
        while (!condition() && watch.Elapsed < TimeSpan.FromSeconds(8))
            _ui.PumpOnce();
        Assert.True(condition(), $"Timed out waiting for {expression}. Position={_player.Position}, pause={_player.IsPaused}, eof={_player.IsAtEof}");
    }

    public void Dispose()
    {
        _player.Dispose();
        _directory.Delete(recursive: true);
    }

    private sealed class FilePicker(string path) : IFilePickerService
    {
        public Task<string?> PickVideoFileAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(path);
    }

    private sealed class TestDispatcher : IUiDispatcher
    {
        private readonly int _owner = Environment.CurrentManagedThreadId;
        private readonly BlockingCollection<Action> _queue = new();
        public bool CheckAccess() => Environment.CurrentManagedThreadId == _owner;
        public void Post(Action action) => _queue.Add(action);

        public void PumpOnce()
        {
            if (_queue.TryTake(out var action, 15))
                action();
        }

        public void PumpFor(TimeSpan duration)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < duration)
                PumpOnce();
        }
    }
}
