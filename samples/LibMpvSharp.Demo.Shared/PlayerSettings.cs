using System.Text.Json.Serialization;

namespace LibMpvSharp.Demo.Shared;

public sealed record PlayerSettings
{
    public static IReadOnlyList<string> ToneMappingPresets { get; } =
    [
        "auto", "st2094-40", "bt.2390", "spline", "st2094-10", "bt.2446a",
        "clip", "mobius", "reinhard", "hable", "gamma", "linear"
    ];

    public string Backend { get; init; } = "Auto";
    public string NativeVo { get; init; } = "gpu-next";
    public string HardwareDecoding { get; init; } = "auto-safe";
    public double Volume { get; init => field = ClampVolume(value); } = 100;
    public bool Muted { get; init; }
    public double Speed { get; init => field = ClampSpeed(value); } = 1;
    public bool LoopFile { get; init; }
    public bool KeepOpen { get; init; } = true;
    public bool Deband { get; init; }
    public bool Interpolation { get; init; }
    public string Scale { get; init; } = "spline36";
    public string ToneMapping { get; init => field = ToneMappingPresets.Contains(value) ? value : "auto"; } = "auto";
    public string VideoSync { get; init; } = "audio";
    public bool AudioPitchCorrection { get; init; } = true;
    public bool ShowStats { get; init; }
    public bool ShowSettings { get; init; }
    public string? LastFilePath { get; init; }

    private static double ClampVolume(double value) => double.IsNaN(value) ? 100 : Math.Clamp(value, 0, 130);
    private static double ClampSpeed(double value) => double.IsNaN(value) ? 1 : Math.Clamp(value, 0.25, 4);
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(PlayerSettings))]
internal partial class SettingsJsonContext : JsonSerializerContext;
