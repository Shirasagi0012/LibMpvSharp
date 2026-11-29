using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using LibMpv.Interop;

namespace LibMpvSharp;

internal static unsafe class MpvMarshaling
{
    private const int MaxNodeDepth = 128;

    private static void ValidateCString(string value)
    {
        if (value.Contains('\0'))
            throw new ArgumentException("Strings passed to libmpv cannot contain an embedded NUL character.", nameof(value));
    }

    public static string DecodeUtf8(sbyte* ptr)
    {
        if (ptr is null)
            return string.Empty;

        ReadOnlySpan<byte> bytes = MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)ptr);
        return bytes.IsEmpty ? string.Empty : Encoding.UTF8.GetString(bytes);
    }

    public static MpvNode ReadNode(mpv_node* node)
    {
        if (node is null)
            return MpvNode.None;

        return ReadNodeCore(node, depth: 0);
    }

    private static MpvNode ReadNodeCore(mpv_node* node, int depth)
    {
        if (depth > MaxNodeDepth)
            throw new InvalidOperationException($"Exceeded maximum mpv_node nesting depth ({MaxNodeDepth}).");

        return node->format switch
        {
            mpv_format.MPV_FORMAT_NONE => MpvNode.None,
            mpv_format.MPV_FORMAT_STRING or mpv_format.MPV_FORMAT_OSD_STRING =>
                MpvNode.FromString(DecodeUtf8(node->u.@string)),
            mpv_format.MPV_FORMAT_FLAG => MpvNode.FromBool(node->u.flag != 0),
            mpv_format.MPV_FORMAT_INT64 => MpvNode.FromInt64(node->u.int64),
            mpv_format.MPV_FORMAT_DOUBLE => MpvNode.FromDouble(node->u.double_),
            mpv_format.MPV_FORMAT_NODE_ARRAY => ReadNodeArray(node->u.list, depth + 1),
            mpv_format.MPV_FORMAT_NODE_MAP => ReadNodeMap(node->u.list, depth + 1),
            mpv_format.MPV_FORMAT_BYTE_ARRAY => ReadByteArray(node->u.ba),
            _ => MpvNode.None,
        };
    }

    private static MpvNode ReadNodeArray(mpv_node_list* list, int depth)
    {
        if (list is null || list->num <= 0 || list->values is null)
            return MpvNode.WrapOwnedArray([]);

        var items = new MpvNode[list->num];
        for (int i = 0; i < list->num; i++)
            items[i] = ReadNodeCore(&list->values[i], depth);

        return MpvNode.WrapOwnedArray(items);
    }

    private static MpvNode ReadNodeMap(mpv_node_list* list, int depth)
    {
        if (list is null || list->num <= 0 || list->values is null || list->keys is null)
            return MpvNode.WrapOwnedMap([]);

        var entries = new Dictionary<string, MpvNode>(list->num, StringComparer.Ordinal);
        for (int i = 0; i < list->num; i++)
        {
            string key = DecodeUtf8(list->keys[i]);
            entries[key] = ReadNodeCore(&list->values[i], depth);
        }

        return MpvNode.WrapOwnedMap(entries);
    }

    private static MpvNode ReadByteArray(mpv_byte_array* byteArray)
    {
        if (byteArray is null || byteArray->size == 0 || byteArray->data is null)
            return MpvNode.WrapOwnedBytes([]);

        int length = checked((int)byteArray->size);
        var copy = new byte[length];
        new ReadOnlySpan<byte>(byteArray->data, length).CopyTo(copy);
        return MpvNode.WrapOwnedBytes(copy);
    }

    internal ref struct Utf8CString : IDisposable
    {
        private byte[]? _rented;
        private readonly ReadOnlySpan<byte> _span;

        public ReadOnlySpan<byte> Span => _span;

        public Utf8CString(string value, Span<byte> initialBuffer)
        {
            ValidateCString(value);
            int maxByteCount = checked(Encoding.UTF8.GetMaxByteCount(value.Length) + 1);
            Span<byte> target;
            if (maxByteCount <= initialBuffer.Length)
            {
                _rented = null;
                target = initialBuffer;
            }
            else
            {
                _rented = ArrayPool<byte>.Shared.Rent(maxByteCount);
                target = _rented;
            }

            int written = Encoding.UTF8.GetBytes(value, target);
            target[written] = 0;
            _span = target[..(written + 1)];
        }

        public void Dispose()
        {
            byte[]? rented = _rented;
            if (rented is not null)
            {
                _rented = null;
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    public static sbyte* AllocUtf8String(string value, List<nint> allocations)
    {
        ValidateCString(value);
        int byteCount = Encoding.UTF8.GetByteCount(value);
        byte* buffer = (byte*)NativeMemory.Alloc((nuint)byteCount + 1);
        allocations.Add((nint)buffer);

        if (byteCount > 0)
            Encoding.UTF8.GetBytes(value.AsSpan(), new Span<byte>(buffer, byteCount));

        buffer[byteCount] = 0;
        return (sbyte*)buffer;
    }

    internal struct NativeUtf8StringArrayScope : IDisposable
    {
        private List<nint>? _allocations;

        public sbyte** Pointer { get; private set; }

        public static NativeUtf8StringArrayScope Create(ReadOnlySpan<string> args)
        {
            if (args.IsEmpty)
                throw new ArgumentException("Command arguments cannot be empty.", nameof(args));

            var allocations = new List<nint>(args.Length + 1);
            try
            {
                sbyte** ptrArray = (sbyte**)NativeMemory.Alloc((nuint)(args.Length + 1), (nuint)sizeof(sbyte*));
                allocations.Add((nint)ptrArray);

                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    if (arg is null)
                        throw new ArgumentException($"Command argument at index {i} cannot be null.", nameof(args));

                    ptrArray[i] = AllocUtf8String(arg, allocations);
                }

                ptrArray[args.Length] = null;
                return new NativeUtf8StringArrayScope
                {
                    _allocations = allocations,
                    Pointer = ptrArray,
                };
            }
            catch
            {
                FreeAll(allocations);
                throw;
            }
        }

        public void Dispose()
        {
            if (_allocations is null)
                return;

            FreeAll(_allocations);
            _allocations = null;
            Pointer = null;
        }
    }

    internal struct NativeMpvNodeScope : IDisposable
    {
        private List<nint>? _allocations;
        public mpv_node RootNode;

        public static NativeMpvNodeScope Create(MpvNode node)
        {
            ArgumentNullException.ThrowIfNull(node);

            var allocations = new List<nint>();
            try
            {
                var scope = new NativeMpvNodeScope { _allocations = allocations };
                WriteNode(node, &scope.RootNode, allocations, depth: 0);
                return scope;
            }
            catch
            {
                FreeAll(allocations);
                throw;
            }
        }

        public void Dispose()
        {
            if (_allocations is null)
                return;

            FreeAll(_allocations);
            _allocations = null;
            RootNode = default;
        }

        private static void WriteNode(MpvNode source, mpv_node* target, List<nint> allocations, int depth)
        {
            if (depth > MaxNodeDepth)
                throw new InvalidOperationException($"Exceeded maximum MpvNode nesting depth ({MaxNodeDepth}).");

            *target = default;

            switch (source.Kind)
            {
                case MpvNodeKind.None:
                    target->format = mpv_format.MPV_FORMAT_NONE;
                    break;

                case MpvNodeKind.String:
                    target->format = mpv_format.MPV_FORMAT_STRING;
                    target->u.@string = AllocUtf8String(source.AsString(), allocations);
                    break;

                case MpvNodeKind.Bool:
                    target->format = mpv_format.MPV_FORMAT_FLAG;
                    target->u.flag = source.AsBool() ? 1 : 0;
                    break;

                case MpvNodeKind.Int64:
                    target->format = mpv_format.MPV_FORMAT_INT64;
                    target->u.int64 = source.AsInt64();
                    break;

                case MpvNodeKind.Double:
                    target->format = mpv_format.MPV_FORMAT_DOUBLE;
                    target->u.double_ = source.AsDouble();
                    break;

                case MpvNodeKind.Array:
                {
                    IReadOnlyList<MpvNode> items = source.AsArray();
                    mpv_node_list* list = (mpv_node_list*)NativeMemory.AllocZeroed((nuint)sizeof(mpv_node_list));
                    allocations.Add((nint)list);

                    list->num = items.Count;
                    if (items.Count > 0)
                    {
                        mpv_node* values = (mpv_node*)NativeMemory.AllocZeroed((nuint)items.Count, (nuint)sizeof(mpv_node));
                        allocations.Add((nint)values);
                        list->values = values;

                        for (int i = 0; i < items.Count; i++)
                            WriteNode(items[i], &values[i], allocations, depth + 1);
                    }

                    target->format = mpv_format.MPV_FORMAT_NODE_ARRAY;
                    target->u.list = list;
                    break;
                }

                case MpvNodeKind.Map:
                {
                    IReadOnlyDictionary<string, MpvNode> map = source.AsMap();
                    mpv_node_list* list = (mpv_node_list*)NativeMemory.AllocZeroed((nuint)sizeof(mpv_node_list));
                    allocations.Add((nint)list);

                    list->num = map.Count;
                    if (map.Count > 0)
                    {
                        sbyte** keys = (sbyte**)NativeMemory.AllocZeroed((nuint)map.Count, (nuint)sizeof(sbyte*));
                        allocations.Add((nint)keys);

                        mpv_node* values = (mpv_node*)NativeMemory.AllocZeroed((nuint)map.Count, (nuint)sizeof(mpv_node));
                        allocations.Add((nint)values);

                        list->keys = keys;
                        list->values = values;

                        int index = 0;
                        foreach (var (key, value) in map)
                        {
                            keys[index] = AllocUtf8String(key, allocations);
                            WriteNode(value, &values[index], allocations, depth + 1);
                            index++;
                        }
                    }

                    target->format = mpv_format.MPV_FORMAT_NODE_MAP;
                    target->u.list = list;
                    break;
                }

                case MpvNodeKind.ByteArray:
                {
                    ReadOnlySpan<byte> bytes = source.AsByteArray().Span;
                    mpv_byte_array* ba = (mpv_byte_array*)NativeMemory.AllocZeroed((nuint)sizeof(mpv_byte_array));
                    allocations.Add((nint)ba);

                    // Allocate at least 1 byte to avoid passing NULL into C memcpy(..., 0) in libmpv.
                    byte* data = (byte*)NativeMemory.Alloc((nuint)Math.Max(1, bytes.Length));
                    allocations.Add((nint)data);

                    if (!bytes.IsEmpty)
                        bytes.CopyTo(new Span<byte>(data, bytes.Length));

                    ba->data = data;
                    ba->size = (nuint)bytes.Length;

                    target->format = mpv_format.MPV_FORMAT_BYTE_ARRAY;
                    target->u.ba = ba;
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(source), source.Kind, "Unsupported MpvNodeKind.");
            }
        }
    }

    private static void FreeAll(List<nint> allocations)
    {
        for (int i = allocations.Count - 1; i >= 0; i--)
        {
            void* ptr = (void*)allocations[i];
            if (ptr is not null)
                NativeMemory.Free(ptr);
        }

        allocations.Clear();
    }
}
