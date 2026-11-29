namespace LibMpvSharp.Tests;

public sealed class MpvNodeTests
{
    [Fact]
    public void PrimitiveNodes_RoundTripTypedAccessorsAndEquality()
    {
        Assert.True(MpvNode.None.IsNone);
        Assert.Equal(MpvNodeKind.None, MpvNode.None.Kind);
        Assert.Equal(MpvNode.None, MpvNode.None);

        MpvNode strNode = "hello 世界";
        Assert.Equal(MpvNodeKind.String, strNode.Kind);
        Assert.Equal("hello 世界", strNode.AsString());
        Assert.True(strNode.TryGetString(out string? s) && s == "hello 世界");
        Assert.Throws<InvalidOperationException>(() => strNode.AsInt64());

        MpvNode boolNode = true;
        Assert.Equal(MpvNodeKind.Bool, boolNode.Kind);
        Assert.True(boolNode.AsBool());
        Assert.Equal(MpvNode.FromBool(true), boolNode);
        Assert.NotEqual(MpvNode.FromBool(false), boolNode);

        MpvNode intNode = 42L;
        Assert.Equal(MpvNodeKind.Int64, intNode.Kind);
        Assert.Equal(42L, intNode.AsInt64());
        Assert.Equal(MpvNode.FromInt64(42), intNode);

        MpvNode doubleNode = 3.5;
        Assert.Equal(MpvNodeKind.Double, doubleNode.Kind);
        Assert.Equal(3.5, doubleNode.AsDouble());
        Assert.Equal(MpvNode.FromDouble(3.5), doubleNode);
    }

    [Fact]
    public void ContainerNodes_AreImmutableAndSupportStructuralEquality()
    {
        byte[] rawBytes = [1, 2, 3, 4];
        MpvNode byteNode = MpvNode.FromByteArray(rawBytes);
        rawBytes[0] = 99;
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, byteNode.AsByteArray().ToArray());

        var sourceDict = new Dictionary<string, MpvNode>
        {
            ["title"] = "sample",
            ["count"] = 3,
            ["tags"] = MpvNode.FromArray("a", "b"),
            ["blob"] = byteNode,
        };

        MpvNode map1 = MpvNode.FromMap(sourceDict);
        sourceDict["title"] = "mutated";

        Assert.Equal("sample", map1.AsMap()["title"].AsString());

        MpvNode map2 = MpvNode.FromMap(new Dictionary<string, MpvNode>
        {
            ["title"] = "sample",
            ["count"] = 3,
            ["tags"] = MpvNode.FromArray("a", "b"),
            ["blob"] = MpvNode.FromByteArray([1, 2, 3, 4]),
        });

        Assert.Equal(map1, map2);
        Assert.True(map1 == map2);
        Assert.False(map1 != map2);
        Assert.True(map1 != MpvNode.FromMap(sourceDict));
        Assert.Equal(map1.GetHashCode(), map2.GetHashCode());
    }

    [Fact]
    public void EqualityOperatorsHandleNullOnEitherSide()
    {
        MpvNode? left = null;
        MpvNode? right = null;
        Assert.True(left == right);
        Assert.True(MpvNode.None != right);
        Assert.True(left != MpvNode.None);
    }

    [Fact]
    public void NativeMarshaling_RejectsEmbeddedNulInMapKeysAndStringValues()
    {
        var invalidKey = MpvNode.FromMap(new Dictionary<string, MpvNode> { ["valid\0suffix"] = 1 });
        var invalidValue = MpvNode.FromArray("valid", "value\0suffix");

        Assert.Throws<ArgumentException>(() => MpvMarshaling.NativeMpvNodeScope.Create(invalidKey));
        Assert.Throws<ArgumentException>(() => MpvMarshaling.NativeMpvNodeScope.Create(invalidValue));
    }

    [Fact]
    public unsafe void NativeMarshaling_RoundTripsComplexNestedMpvNode()
    {
        MpvNode original = MpvNode.FromMap(new Dictionary<string, MpvNode>
        {
            ["none"] = MpvNode.None,
            ["str"] = "你好 libmpv",
            ["empty_str"] = "",
            ["flag_true"] = true,
            ["flag_false"] = false,
            ["int64"] = -9876543210L,
            ["double"] = 123.456,
            ["empty_array"] = MpvNode.FromArray(),
            ["empty_map"] = MpvNode.FromMap([]),
            ["empty_bytes"] = MpvNode.FromByteArray([]),
            ["bytes"] = MpvNode.FromByteArray([0, 1, 127, 128, 255]),
            ["nested"] = MpvNode.FromArray(
                "item1",
                MpvNode.FromMap(new Dictionary<string, MpvNode>
                {
                    ["inner"] = MpvNode.FromArray(1, 2.5, false),
                })),
        });

        using var nativeScope = MpvMarshaling.NativeMpvNodeScope.Create(original);
        MpvNode roundTripped = MpvMarshaling.ReadNode(&nativeScope.RootNode);

        Assert.Equal(original, roundTripped);
    }
}
