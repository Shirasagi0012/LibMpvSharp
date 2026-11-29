using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace LibMpvSharp;

public sealed class MpvNode : IEquatable<MpvNode>
{
    private static readonly ReadOnlyCollection<MpvNode> EmptyArray = new(Array.Empty<MpvNode>());
    private static readonly ReadOnlyDictionary<string, MpvNode> EmptyMap = new(new Dictionary<string, MpvNode>(StringComparer.Ordinal));

    public static MpvNode None { get; } = new(MpvNodeKind.None);

    private readonly long _int64Value;
    private readonly double _doubleValue;
    private readonly object? _objectValue;

    public MpvNodeKind Kind { get; }

    public bool IsNone => Kind == MpvNodeKind.None;

    private MpvNode(MpvNodeKind kind, long int64Value = 0, double doubleValue = 0, object? objectValue = null)
    {
        Kind = kind;
        _int64Value = int64Value;
        _doubleValue = doubleValue;
        _objectValue = objectValue;
    }

    public static MpvNode FromString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new MpvNode(MpvNodeKind.String, objectValue: value);
    }

    public static MpvNode FromBool(bool value) =>
        new(MpvNodeKind.Bool, int64Value: value ? 1 : 0);

    public static MpvNode FromInt64(long value) =>
        new(MpvNodeKind.Int64, int64Value: value);

    public static MpvNode FromDouble(double value) =>
        new(MpvNodeKind.Double, doubleValue: value);

    public static MpvNode FromArray(params ReadOnlySpan<MpvNode> items)
    {
        if (items.IsEmpty)
            return new MpvNode(MpvNodeKind.Array, objectValue: EmptyArray);

        var copy = new MpvNode[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            copy[i] = items[i] ?? throw new ArgumentException("Array elements cannot be null.", nameof(items));
        }

        return new MpvNode(MpvNodeKind.Array, objectValue: Array.AsReadOnly(copy));
    }

    public static MpvNode FromArray(IEnumerable<MpvNode> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var list = new List<MpvNode>();
        foreach (MpvNode item in items)
        {
            if (item is null)
                throw new ArgumentException("Array elements cannot be null.", nameof(items));

            list.Add(item);
        }

        return list.Count == 0
            ? new MpvNode(MpvNodeKind.Array, objectValue: EmptyArray)
            : new MpvNode(MpvNodeKind.Array, objectValue: Array.AsReadOnly(list.ToArray()));
    }

    public static MpvNode FromMap(IEnumerable<KeyValuePair<string, MpvNode>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var dict = new Dictionary<string, MpvNode>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry.Key is null)
                throw new ArgumentException("Map keys cannot be null.", nameof(entries));
            if (entry.Value is null)
                throw new ArgumentException("Map values cannot be null.", nameof(entries));

            dict[entry.Key] = entry.Value;
        }

        return dict.Count == 0
            ? new MpvNode(MpvNodeKind.Map, objectValue: EmptyMap)
            : new MpvNode(MpvNodeKind.Map, objectValue: new ReadOnlyDictionary<string, MpvNode>(dict));
    }

    public static MpvNode FromByteArray(ReadOnlySpan<byte> bytes)
    {
        byte[] copy = bytes.IsEmpty ? [] : bytes.ToArray();
        return new MpvNode(MpvNodeKind.ByteArray, objectValue: copy);
    }

    public bool TryGetString([NotNullWhen(true)] out string? value)
    {
        if (Kind == MpvNodeKind.String)
        {
            value = (string)_objectValue!;
            return true;
        }

        value = null;
        return false;
    }

    public bool TryGetBool(out bool value)
    {
        if (Kind == MpvNodeKind.Bool)
        {
            value = _int64Value != 0;
            return true;
        }

        value = false;
        return false;
    }

    public bool TryGetInt64(out long value)
    {
        if (Kind == MpvNodeKind.Int64)
        {
            value = _int64Value;
            return true;
        }

        value = 0;
        return false;
    }

    public bool TryGetDouble(out double value)
    {
        if (Kind == MpvNodeKind.Double)
        {
            value = _doubleValue;
            return true;
        }

        value = 0;
        return false;
    }

    public bool TryGetArray([NotNullWhen(true)] out IReadOnlyList<MpvNode>? value)
    {
        if (Kind == MpvNodeKind.Array)
        {
            value = (IReadOnlyList<MpvNode>)_objectValue!;
            return true;
        }

        value = null;
        return false;
    }

    public bool TryGetMap([NotNullWhen(true)] out IReadOnlyDictionary<string, MpvNode>? value)
    {
        if (Kind == MpvNodeKind.Map)
        {
            value = (IReadOnlyDictionary<string, MpvNode>)_objectValue!;
            return true;
        }

        value = null;
        return false;
    }

    public bool TryGetByteArray(out ReadOnlyMemory<byte> value)
    {
        if (Kind == MpvNodeKind.ByteArray)
        {
            value = (byte[])_objectValue!;
            return true;
        }

        value = default;
        return false;
    }

    public string AsString() =>
        TryGetString(out string? value) ? value : throw CreateInvalidKindException(MpvNodeKind.String);

    public bool AsBool() =>
        TryGetBool(out bool value) ? value : throw CreateInvalidKindException(MpvNodeKind.Bool);

    public long AsInt64() =>
        TryGetInt64(out long value) ? value : throw CreateInvalidKindException(MpvNodeKind.Int64);

    public double AsDouble() =>
        TryGetDouble(out double value) ? value : throw CreateInvalidKindException(MpvNodeKind.Double);

    public IReadOnlyList<MpvNode> AsArray() =>
        TryGetArray(out IReadOnlyList<MpvNode>? value) ? value : throw CreateInvalidKindException(MpvNodeKind.Array);

    public IReadOnlyDictionary<string, MpvNode> AsMap() =>
        TryGetMap(out IReadOnlyDictionary<string, MpvNode>? value) ? value : throw CreateInvalidKindException(MpvNodeKind.Map);

    public ReadOnlyMemory<byte> AsByteArray() =>
        TryGetByteArray(out ReadOnlyMemory<byte> value) ? value : throw CreateInvalidKindException(MpvNodeKind.ByteArray);

    internal static MpvNode WrapOwnedArray(MpvNode[] items) =>
        items.Length == 0
            ? new MpvNode(MpvNodeKind.Array, objectValue: EmptyArray)
            : new MpvNode(MpvNodeKind.Array, objectValue: Array.AsReadOnly(items));

    internal static MpvNode WrapOwnedMap(Dictionary<string, MpvNode> entries) =>
        entries.Count == 0
            ? new MpvNode(MpvNodeKind.Map, objectValue: EmptyMap)
            : new MpvNode(MpvNodeKind.Map, objectValue: new ReadOnlyDictionary<string, MpvNode>(entries));

    internal static MpvNode WrapOwnedBytes(byte[] bytes) =>
        new(MpvNodeKind.ByteArray, objectValue: bytes);

    public bool Equals(MpvNode? other)
    {
        if (ReferenceEquals(this, other))
            return true;

        if (other is null || Kind != other.Kind)
            return false;

        return Kind switch
        {
            MpvNodeKind.None => true,
            MpvNodeKind.String => string.Equals((string)_objectValue!, (string)other._objectValue!, StringComparison.Ordinal),
            MpvNodeKind.Bool => _int64Value == other._int64Value,
            MpvNodeKind.Int64 => _int64Value == other._int64Value,
            MpvNodeKind.Double => BitConverter.DoubleToInt64Bits(_doubleValue) == BitConverter.DoubleToInt64Bits(other._doubleValue),
            MpvNodeKind.ByteArray => ((byte[])_objectValue!).AsSpan().SequenceEqual((byte[])other._objectValue!),
            MpvNodeKind.Array => SequenceEqual((IReadOnlyList<MpvNode>)_objectValue!, (IReadOnlyList<MpvNode>)other._objectValue!),
            MpvNodeKind.Map => MapEqual((IReadOnlyDictionary<string, MpvNode>)_objectValue!, (IReadOnlyDictionary<string, MpvNode>)other._objectValue!),
            _ => false,
        };
    }

    public override bool Equals(object? obj) => obj is MpvNode other && Equals(other);

    public static bool operator ==(MpvNode? left, MpvNode? right) => Equals(left, right);

    public static bool operator !=(MpvNode? left, MpvNode? right) => !(left == right);

    public override int GetHashCode()
    {
        return Kind switch
        {
            MpvNodeKind.None => HashCode.Combine(Kind),
            MpvNodeKind.String => HashCode.Combine(Kind, StringComparer.Ordinal.GetHashCode((string)_objectValue!)),
            MpvNodeKind.Bool or MpvNodeKind.Int64 => HashCode.Combine(Kind, _int64Value),
            MpvNodeKind.Double => HashCode.Combine(Kind, BitConverter.DoubleToInt64Bits(_doubleValue)),
            MpvNodeKind.ByteArray => HashCode.Combine(Kind, ((byte[])_objectValue!).Length),
            MpvNodeKind.Array => HashCode.Combine(Kind, ((IReadOnlyList<MpvNode>)_objectValue!).Count),
            MpvNodeKind.Map => HashCode.Combine(Kind, ((IReadOnlyDictionary<string, MpvNode>)_objectValue!).Count),
            _ => HashCode.Combine(Kind),
        };
    }

    public override string ToString()
    {
        return Kind switch
        {
            MpvNodeKind.None => "None",
            MpvNodeKind.String => (string)_objectValue!,
            MpvNodeKind.Bool => _int64Value != 0 ? "true" : "false",
            MpvNodeKind.Int64 => _int64Value.ToString(CultureInfo.InvariantCulture),
            MpvNodeKind.Double => _doubleValue.ToString(CultureInfo.InvariantCulture),
            MpvNodeKind.Array => $"Array[{((IReadOnlyList<MpvNode>)_objectValue!).Count}]",
            MpvNodeKind.Map => $"Map[{((IReadOnlyDictionary<string, MpvNode>)_objectValue!).Count}]",
            MpvNodeKind.ByteArray => $"ByteArray[{((byte[])_objectValue!).Length}]",
            _ => Kind.ToString(),
        };
    }

    public static implicit operator MpvNode(string value) => FromString(value);
    public static implicit operator MpvNode(bool value) => FromBool(value);
    public static implicit operator MpvNode(long value) => FromInt64(value);
    public static implicit operator MpvNode(int value) => FromInt64(value);
    public static implicit operator MpvNode(double value) => FromDouble(value);

    private InvalidOperationException CreateInvalidKindException(MpvNodeKind expected) =>
        new($"Cannot read MpvNode of kind {Kind} as {expected}.");

    private static bool SequenceEqual(IReadOnlyList<MpvNode> left, IReadOnlyList<MpvNode> right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            if (!left[i].Equals(right[i]))
                return false;
        }

        return true;
    }

    private static bool MapEqual(IReadOnlyDictionary<string, MpvNode> left, IReadOnlyDictionary<string, MpvNode> right)
    {
        if (left.Count != right.Count)
            return false;

        foreach (var (key, value) in left)
        {
            if (!right.TryGetValue(key, out MpvNode? otherValue) || !value.Equals(otherValue))
                return false;
        }

        return true;
    }
}
