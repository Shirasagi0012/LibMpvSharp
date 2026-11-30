using System.Globalization;
using System.Text;

namespace LibMpvSharp.Demo.Shared.Settings;

// The edit buffer uses one item per line. Pass string lists as nodes so a path or a
// header containing mpv's list separator remains one element on every platform.
internal static class OptionText
{
    public static string[] Lines(string value) => value.Length == 0 ? [] : value.ReplaceLineEndings("\n").Split('\n');

    private static bool IsList(SettingOption option) =>
        option.Control.Kind is EditorKind.OrderedList or EditorKind.FileList;

    public static void Set(MpvClient client, string property, SettingOption option, string value)
    {
        if (IsList(option) && option.Control.ListSeparator == null)
            client.SetProperty(property, ToArray(value));
        else
            client.SetProperty(property, ToNativeText(option, value));
    }

    public static void Set(MpvPlayerConfiguration config, SettingOption option, string value)
    {
        if (IsList(option) && option.Control.ListSeparator == null)
            config.SetOption(option.Key, ToArray(value));
        else
            config.SetOption(option.Key, ToNativeText(option, value));
    }

    private static MpvNode ToArray(string value) => MpvNode.FromArray(Lines(value).Select(MpvNode.FromString));

    private static string ToNativeText(SettingOption option, string value) => option.Control.Kind switch
    {
        EditorKind.OrderedList when option.Control.ListSeparator is { } sep => string.Join(sep, Lines(value)),
        EditorKind.KeyValues => string.Join(',', Lines(value).Select(line =>
        {
            int equals = line.IndexOf('=');
            if (equals < 1) throw new FormatException("Enter each pair as key=value.");
            return Quote(line[..equals]) + "=" + Quote(line[(equals + 1)..]);
        })),
        EditorKind.FilterChain or EditorKind.ObjectList => string.Join(',', Lines(value)),
        _ => value
    };

    private static string Quote(string value) =>
        value.Length > 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or '/')
            ? value : $"%{Encoding.UTF8.GetByteCount(value)}%{value}";

    public static string? Read(MpvClient client, SettingOption option)
    {
        string path = "options/" + option.Key;
        if (option.Control.Kind is EditorKind.OrderedList or EditorKind.FileList or EditorKind.ObjectList or
            EditorKind.FilterChain or EditorKind.KeyValues && client.TryGetPropertyNode(path, out var node))
        {
            if (node.TryGetArray(out var items)) return string.Join('\n', items.Select(ItemText));
            if (node.TryGetMap(out var pairs)) return string.Join('\n', pairs.Select(p => $"{p.Key}={p.Value}"));
        }
        if (!client.TryGetPropertyString(path, out string? value)) return null;
        return option.Control.ListSeparator is { } separator ? value.Replace(separator, '\n') : value;
    }

    private static string ItemText(MpvNode item)
    {
        if (!item.TryGetMap(out var obj) || !obj.TryGetValue("name", out var name)) return item.ToString();
        var label = obj.TryGetValue("label", out var l) ? $"@{l}:" : "";
        var disabled = obj.TryGetValue("enabled", out var enabled) && enabled.TryGetBool(out var b) && !b ? "!" : "";
        var args = obj.TryGetValue("params", out var p) && p.TryGetMap(out var pairs) && pairs.Count > 0
            ? "=" + string.Join(':', pairs.Select(pair => Quote(pair.Key) + "=" + Quote(pair.Value.ToString()))) : "";
        return $"{label}{disabled}{name}{args}";
    }

    public static void Validate(SettingOption option, string value, double? min, double? max)
    {
        if (value.Contains('\0')) throw new FormatException("A value cannot contain a null character.");
        double number;
        switch (option.Control.Kind)
        {
            case EditorKind.Integer:
                if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer))
                    throw new FormatException("Enter a whole number.");
                number = integer;
                break;
            case EditorKind.Number or EditorKind.Slider or EditorKind.SliderWithNumber:
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) || !double.IsFinite(number))
                    throw new FormatException("Enter a finite number using a decimal point.");
                break;
            case EditorKind.Toggle when value is not ("yes" or "no"):
                throw new FormatException("Choose yes or no.");
            default:
                _ = ToNativeText(option, value);
                return;
        }
        if (number < min) throw new FormatException($"The minimum is {min}.");
        if (number > max) throw new FormatException($"The maximum is {max}.");
    }
}
