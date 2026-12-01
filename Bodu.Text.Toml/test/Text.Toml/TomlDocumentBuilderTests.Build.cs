// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilderTests.Build.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlDocumentBuilder.Build" />, <see cref="TomlDocumentBuilder.TakeStore" /> and
/// <see cref="TomlDocumentBuilder.Release" />: what a build leaves in the builder's rented store, and that nothing of
/// one build survives into the next, whether the first succeeded or failed.
/// </summary>
public sealed partial class TomlDocumentBuilderTests
{
    /// <summary>
    /// Verifies that a build asked to decode keys decodes the key of every row a key names, and leaves the root and
    /// every array element without one.
    /// </summary>
    [TestMethod]
    public void Build_WhenDecodingKeys_ShouldDecodeTheKeyOfEveryKeyedRow()
    {
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build("a = [1, { \"b\\u00e9\" = 2 }]\n"u8, decodeKeys: true, recordKeyOffsets: false);

        string?[] keys = builder.KeyStrings!;
        TomlReaderRow[] rows = builder.Rows;
        int array = rows[0].FirstChild;
        int first = rows[array].FirstChild;
        int inline = rows[first].NextSibling;
        int inner = rows[inline].FirstChild;

        Assert.IsNull(keys[0], "The root.");
        Assert.AreEqual("a", keys[array]);
        Assert.IsNull(keys[first], "The first element.");
        Assert.IsNull(keys[inline], "The second element.");
        Assert.AreEqual("b\u00e9", keys[inner]);
        builder.Release();
    }

    /// <summary>
    /// Verifies that a build asked to decode keys leaves the root and every array element without a key even when the
    /// rented buffer of decoded keys still holds keys from an earlier renter, which the shared pool allows.
    /// </summary>
    [TestMethod]
    public void Build_WhenRentedKeysAreStale_ShouldLeaveEveryRowNoKeyNamesWithoutOne()
    {
        // The buffer is rented, filled and returned on this thread, so the build's own rent of a buffer of the same
        // size takes it back from the thread's slot of the shared pool.
        string?[] stale = ArrayPool<string?>.Shared.Rent(TomlDocumentBuilder.EstimateRowCapacity(0));
        stale.AsSpan().Fill("stale");
        ArrayPool<string?>.Shared.Return(stale);

        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build("a = [1, \"two\", [3], { b = 4 }]\n"u8, decodeKeys: true, recordKeyOffsets: false);
        try
        {
            if (!ReferenceEquals(stale, builder.KeyStrings))
                Assert.Inconclusive("The shared pool handed the build another buffer.");

            string?[] keys = builder.KeyStrings!;
            TomlReaderRow[] rows = builder.Rows;
            int array = rows[0].FirstChild;
            int first = rows[array].FirstChild;
            int second = rows[first].NextSibling;
            int third = rows[second].NextSibling;
            int fourth = rows[third].NextSibling;
            int nested = rows[third].FirstChild;
            int inner = rows[fourth].FirstChild;

            Assert.IsNull(keys[0], "The root.");
            Assert.AreEqual("a", keys[array]);
            Assert.IsNull(keys[first], "The integer element.");
            Assert.IsNull(keys[second], "The string element.");
            Assert.IsNull(keys[third], "The array element.");
            Assert.IsNull(keys[nested], "The element of the nested array.");
            Assert.IsNull(keys[fourth], "The inline table element.");
            Assert.AreEqual("b", keys[inner]);
        }
        finally
        {
            builder.Release();
        }
    }

    /// <summary>
    /// Verifies that a build not asked to decode keys decodes none, while every row a key names still holds the UTF-8
    /// bytes of its key, a key spelled with escapes the bytes of its decoded text.
    /// </summary>
    [TestMethod]
    public void Build_WhenNotDecodingKeys_ShouldHoldEachKeysUtf8Bytes()
    {
        byte[] source = Encoding.UTF8.GetBytes("plain = 1\n'lit' = 2\n\"b\\u00e9\\t\" = 3\n");
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build(source, decodeKeys: false, recordKeyOffsets: false);

        Assert.IsNull(builder.KeyStrings);
        TomlReaderRow[] rows = builder.Rows;
        int plain = rows[0].FirstChild;
        int literal = rows[plain].NextSibling;
        int escaped = rows[literal].NextSibling;
        ReadOnlySpan<byte> escapedKeys = builder.EscapedKeys.AsSpan(0, builder.EscapedKeyCount);

        Assert.IsTrue(rows[plain].GetKey(source, escapedKeys).SequenceEqual("plain"u8));
        Assert.IsTrue(rows[literal].GetKey(source, escapedKeys).SequenceEqual("lit"u8));
        Assert.IsTrue(rows[escaped].GetKey(source, escapedKeys).SequenceEqual("b\u00e9\t"u8));
        Assert.IsTrue(rows[escaped].KeyIsEscaped);
        Assert.IsFalse(rows[plain].KeyIsEscaped);
        builder.Release();
    }

    /// <summary>
    /// Verifies that a build that fails part of the way through returns every buffer it rented and leaves the builder
    /// empty, so the next build starts from nothing.
    /// </summary>
    [TestMethod]
    public void Build_WhenParseFails_ShouldReleaseEveryBuffer()
    {
        var toml = new StringBuilder();
        for (int i = 0; i < 500; i++)
            toml.Append("\"k\\u00e9").Append(i).Append("\" = ").Append(i).Append('\n');

        toml.Append("broken = [1, 2\n");
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);

        _ = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            builder.Build(Encoding.UTF8.GetBytes(toml.ToString()), decodeKeys: true, recordKeyOffsets: true);
        });

        Assert.AreEqual(0, builder.Rows.Length);
        Assert.AreEqual(0, builder.RowCount);
        Assert.IsNull(builder.KeyStrings);
        Assert.IsNull(builder.EscapedKeys);
        Assert.AreEqual(0, builder.EscapedKeyCount);
        Assert.IsNull(builder.KeyOffsets);
        Assert.AreEqual(0, builder.KeyOffsetCount);
    }

    /// <summary>
    /// Verifies that a second build in the same builder holds only its own document: its rows, keys and offsets, and
    /// none of the escaped keys of the first.
    /// </summary>
    [TestMethod]
    public void Build_WhenCalledAgain_ShouldHoldOnlyTheSecondDocument()
    {
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build("\"\\u0061\" = 1\nb.c = 2\n"u8, decodeKeys: true, recordKeyOffsets: true);

        builder.Build("  z = 9\n"u8, decodeKeys: true, recordKeyOffsets: true);

        Assert.AreEqual(2, builder.RowCount);
        Assert.AreEqual("z", builder.KeyStrings![1]);
        Assert.AreEqual(0, builder.EscapedKeyCount);
        Assert.AreEqual(2, builder.KeyOffsetCount);
        Assert.AreEqual(-1, builder.KeyOffsets![0]);
        Assert.AreEqual(2, builder.KeyOffsets[1]);
        builder.Release();
    }

    /// <summary>
    /// Verifies that taking the store leaves the builder without it, so that releasing the builder afterwards returns
    /// nothing the taker now owns.
    /// </summary>
    [TestMethod]
    public void TakeStore_WhenCalled_ShouldLeaveTheBuilderWithoutTheStore()
    {
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build("\"\\u0061\" = 1\n"u8, decodeKeys: true, recordKeyOffsets: false);

        builder.TakeStore(out TomlReaderRow[] rows, out int rowCount, out string?[]? keys, out byte[]? escapedKeys, out int escapedKeyCount, out TomlKeyIndex index);
        builder.Release();

        Assert.AreEqual(2, rowCount);
        Assert.AreEqual("a", keys![1]);
        Assert.AreEqual(1, escapedKeyCount);
        Assert.AreEqual((byte)'a', escapedKeys![0]);
        Assert.AreEqual(0, builder.Rows.Length);
        Assert.IsNull(builder.KeyStrings);
        Assert.IsNull(builder.EscapedKeys);
        Assert.AreEqual(TomlReaderNodeKind.Table, rows[0].Kind);
        index.Release();
    }

    /// <summary>
    /// Verifies that releasing a builder twice, or one that holds nothing, has no further effect, and that the builder
    /// builds again afterwards.
    /// </summary>
    [TestMethod]
    public void Release_WhenCalledTwice_ShouldHaveNoFurtherEffect()
    {
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Release();
        builder.Build("a = 1\n"u8, decodeKeys: false, recordKeyOffsets: false);

        builder.Release();
        builder.Release();
        builder.Build("b = 2\n"u8, decodeKeys: true, recordKeyOffsets: false);

        Assert.AreEqual("b", builder.KeyStrings![1]);
        builder.Release();
    }

    /// <summary>
    /// Verifies that a document with many more rows than its length suggests, so that the store grows past the size
    /// estimated for it, keeps every row and key as it grows.
    /// </summary>
    [TestMethod]
    public void Build_WhenStoreOutgrowsItsEstimate_ShouldKeepEveryRow()
    {
        const int Count = 5_000;
        var toml = new StringBuilder("a = [");
        for (int i = 0; i < Count; i++)
            toml.Append(i % 10).Append(',');

        toml.Append("]\n");
        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build(Encoding.UTF8.GetBytes(toml.ToString()), decodeKeys: true, recordKeyOffsets: true);

        Assert.AreEqual(Count + 2, builder.RowCount);
        Assert.AreEqual("a", builder.KeyStrings![1]);
        int child = builder.Rows[1].FirstChild;
        for (int i = 0; i < Count; i++)
        {
            Assert.AreEqual((long)(i % 10), builder.Rows[child].AsInt64(), $"Element {i}.");
            child = builder.Rows[child].NextSibling;
        }

        Assert.AreEqual(-1, child);
        builder.Release();
    }
}
