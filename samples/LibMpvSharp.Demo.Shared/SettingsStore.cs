using System.Text.Json;

namespace LibMpvSharp.Demo.Shared;

public sealed class SettingsStore(string path) : IDisposable
{
    private const int DebounceMilliseconds = 250;
    private readonly string _path = Path.GetFullPath(path);
    private readonly Lock _gate = new();
    private Timer? _timer;
    private PlayerSettings? _pending;
    private long _dueAt;
    private bool _disposed;

    public static string GetDefaultPath(string appName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LibMpvSharp", "demo", appName + ".json");

    public PlayerSettings Load()
    {
        try
        {
            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.PlayerSettings) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void ScheduleSave(PlayerSettings settings)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _pending = settings;
            _dueAt = Environment.TickCount64 + DebounceMilliseconds;
            _timer ??= new Timer(OnTimer);
            _timer.Change(DebounceMilliseconds, Timeout.Infinite);
        }
    }

    private void OnTimer(object? state)
    {
        lock (_gate)
        {
            if (_disposed || _pending is null)
                return;

            // A previously queued callback may run after a newer change rearmed the timer.
            var remaining = _dueAt - Environment.TickCount64;
            if (remaining > 0)
            {
                _timer!.Change(remaining, Timeout.Infinite);
                return;
            }

            try { WritePending(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep the snapshot for the next edit or explicit flush.
            }
        }
    }

    public void Flush()
    {
        lock (_gate)
            WritePending();
    }

    private void WritePending()
    {
        if (_pending is null)
            return;

        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
                JsonSerializer.Serialize(stream, _pending, SettingsJsonContext.Default.PlayerSettings);
            File.Move(temporary, _path, overwrite: true);
            _pending = null;
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer?.Dispose();
            WritePending();
        }
    }
}
