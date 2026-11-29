using System.Collections.Concurrent;
using System.Diagnostics;
using LibMpvSharp.Demo.Shared;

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
        Assert.Equal(63, settings.Load().Volume);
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
        Play();
        _player.BeginSeek();
        _player.EndSeek(7.8);
        Until(() => _player.IsAtEof && _player.IsPaused);
        _player.TogglePlayPauseCommand.Execute(null);
        Until(() => !_player.IsAtEof && !_player.IsPaused && _player.Position is > 0 and < 1);
        Assert.True(_player.HasMedia);
    }

    [Fact]
    public void SettingsApplyToMpvAndExternalChangesFlowBackToBindingsAndDisk()
    {
        Play();
        _player.SelectedBackend = TestBackend.Software;
        _player.NativeVo = "gpu";
        _player.SetSpeedCommand.Execute(1.25);
        _player.AdjustVolumeCommand.Execute(50.0);
        _player.ToggleMuteCommand.Execute(null);
        _player.Deband = true;
        _player.LoopFile = true;
        _player.Scale = "lanczos";
        Assert.Equal("auto", _player.Client.GetPropertyString("tone-mapping"));
        _player.ToneMapping = "st2094-40";
        _player.HardwareDecoding = "no";
        _player.Interpolation = true;
        _player.VideoSync = "display-resample";
        _player.AudioPitchCorrection = false;
        _player.KeepOpen = false;
        _player.ToggleSettingsCommand.Execute(null);
        var client = _player.Client;
        Assert.Equal("1.25x", _player.SpeedText);
        Assert.Equal(1.25, client.GetPropertyDouble("speed"));
        Assert.Equal(130, client.GetPropertyDouble("volume"));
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
        Assert.Equal("Software", settings.Backend);
        Assert.Equal("gpu", settings.NativeVo);
        Assert.Equal("st2094-40", settings.ToneMapping);
        Assert.Equal(42, settings.Volume);
        Assert.Equal(0.5, settings.Speed);
        Assert.True(settings.ShowSettings);
        Assert.True(settings.LoopFile);
        Assert.Equal(Clip, settings.LastFilePath);
    }

    [Fact]
    public void StartupAppliesSavedOptionsBeforeTheFirstFile()
    {
        var store = new SettingsStore(SettingsPath);
        store.ScheduleSave(new()
        {
            Backend = "UnknownBackend", NativeVo = "gpu", Volume = 77, Speed = 1.5, Muted = true,
            KeepOpen = false, LoopFile = true, Scale = "lanczos", Deband = true, HardwareDecoding = "no",
            ToneMapping = "bt.2390"
        });
        store.Flush();
        using var reopened = new PlayerViewModel<TestBackend>(_ui, new FilePicker(Clip), store);
        Assert.Equal(TestBackend.Auto, reopened.SelectedBackend);
        Assert.Equal("gpu", reopened.NativeVo);
        Assert.Equal("bt.2390", reopened.ToneMapping);
        var client = reopened.Client;
        Assert.Equal("libmpv", client.GetPropertyString("options/vo"));
        Assert.Equal("bt.2390", client.GetPropertyString("tone-mapping"));
        Assert.Equal(0, client.GetPropertyInt64("osd-level"));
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
    public void ResetRestoresDefaultOptionsAndPersistsThem()
    {
        _player.SelectedBackend = TestBackend.NativeWindow;
        _player.Muted = true;
        _player.Deband = true;
        _player.Volume = 3;
        _player.ToneMapping = "spline";
        _player.ShowSettings = true;
        _player.ResetSettingsCommand.Execute(null);
        Assert.Equal(TestBackend.Auto, _player.SelectedBackend);
        Assert.Equal("auto", _player.ToneMapping);
        Assert.Equal("auto", _player.Client.GetPropertyString("tone-mapping"));
        Assert.False(_player.ShowSettings);
        Assert.False(_player.Client.GetPropertyBool("deband"));
        Assert.False(_player.Client.GetPropertyBool("mute"));
        Assert.Equal(100, _player.Client.GetPropertyDouble("volume"));
        _player.Dispose();
        using var saved = new SettingsStore(SettingsPath);
        Assert.Equal(new PlayerSettings(), saved.Load());
    }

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
