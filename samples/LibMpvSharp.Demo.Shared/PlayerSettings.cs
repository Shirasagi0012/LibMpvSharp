using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using LibMpvSharp.Demo.Shared.Settings;

namespace LibMpvSharp.Demo.Shared;

public sealed record HostSettings
{
    public string Backend { get; init; } = "Auto";
    public string NativeVo { get; init; } = "gpu-next";
    public bool ShowStats { get; init; }
    public string? LastFilePath { get; init; }
    public ImmutableDictionary<string, string> Window { get; init; } = ImmutableDictionary<string, string>.Empty;
}

public sealed record PlayerSettings
{
    public HostSettings Host { get; init; } = new();
    [JsonConverter(typeof(OptionPreferencesConverter))]
    public ImmutableDictionary<string, string> Mpv { get; init; } = ImmutableDictionary<string, string>.Empty;

    internal static PlayerSettings Read(Stream stream)
    {
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return new();
        if (root.TryGetProperty("host", out _) || root.TryGetProperty("mpv", out _))
            return root.Deserialize(SettingsJsonContext.Default.PlayerSettings) ?? new();

        // Legacy files stored the entire settings panel, including its initial values.
        var options = ImmutableDictionary.CreateBuilder<string, string>();
        Copy("hardwareDecoding", "hwdec", "auto-safe");
        Copy("scale", "scale", "spline36");
        Copy("toneMapping", "tone-mapping", "auto");
        Copy("videoSync", "video-sync", "audio");
        Flag("muted", "mute", false);
        Flag("deband", "deband", false);
        Flag("interpolation", "interpolation", false);
        Flag("keepOpen", "keep-open", true);
        Flag("audioPitchCorrection", "audio-pitch-correction", true);
        Flag("loopFile", "loop-file", false, "inf");
        Number("volume", "volume", 100, 0, 130);
        Number("speed", "speed", 1, 0.25, 4);
        return new() { Host = root.Deserialize(SettingsJsonContext.Default.HostSettings) ?? new(), Mpv = options.ToImmutable() };

        void Copy(string field, string key, string initial)
        {
            if (root.TryGetProperty(field, out var token) && token.ValueKind == JsonValueKind.String &&
                token.GetString() is { } value && value != initial)
                options[key] = value;
        }
        void Flag(string field, string key, bool initial, string enabled = "yes")
        {
            if (root.TryGetProperty(field, out var token) && token.ValueKind is JsonValueKind.True or JsonValueKind.False &&
                token.GetBoolean() != initial)
                options[key] = token.GetBoolean() ? enabled : "no";
        }
        void Number(string field, string key, double initial, double min, double max)
        {
            if (root.TryGetProperty(field, out var token) && token.ValueKind == JsonValueKind.Number &&
                token.TryGetDouble(out var value) && value != initial && double.IsFinite(value))
                options[key] = Math.Clamp(value, min, max).ToString(CultureInfo.InvariantCulture);
        }
    }
}

// Keep ordered entries readable in the preferences file, including repeated keys
// and a trailing empty object used for native output fallback.
internal sealed class OptionPreferencesConverter : JsonConverter<ImmutableDictionary<string, string>>
{
    public override ImmutableDictionary<string, string> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
        var result = ImmutableDictionary.CreateBuilder<string, string>();
        foreach (var p in document.RootElement.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.String) result[p.Name] = p.Value.GetString()!;
            else if (p.Value.ValueKind == JsonValueKind.Array && p.Value.EnumerateArray().All(i => i.ValueKind == JsonValueKind.String))
                result[p.Name] = string.Join('\n', p.Value.EnumerateArray().Select(i => i.GetString()));
        }
        return result.ToImmutable();
    }

    public override void Write(Utf8JsonWriter writer, ImmutableDictionary<string, string> value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var (key, text) in value.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (PlayerSettingsCatalog.Catalog.ByKey.TryGetValue(key, out var loc) &&
                loc.Option.Control.Kind is EditorKind.OrderedList or EditorKind.FileList or EditorKind.KeyValues or EditorKind.ObjectList or EditorKind.FilterChain)
            {
                writer.WriteStartArray(key);
                foreach (var line in OptionText.Lines(text)) writer.WriteStringValue(line);
                writer.WriteEndArray();
            }
            else writer.WriteString(key, text);
        }
        writer.WriteEndObject();
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(PlayerSettings))]
[JsonSerializable(typeof(HostSettings))]
internal partial class SettingsJsonContext : JsonSerializerContext;
