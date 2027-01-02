// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeAllocationTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Test.Diagnostics;
using Bodu.Text.Bencode.Document;
using Bodu.Text.Bencode.Nodes;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Characterizes the managed-heap allocation profile of the principal read and write paths, recording a baseline that
/// allocation regressions can be measured against - the same contract <c>TomlAllocationTests</c> pins for the TOML
/// package. The lexical reader is pinned near-zero; the materializing pipelines are bounded by a multiple of the
/// input size.
/// </summary>
/// <remarks>
/// Allocation counts from <see cref="GC.GetAllocatedBytesForCurrentThread" /> are independent of CPU speed, so these
/// bounds are stable across machines. Each measurement runs the operation once to absorb one-time JIT, pool, and
/// cache initialization, then measures a second run.
/// </remarks>
[TestClass]
public sealed class BencodeAllocationTests
{
    /// <summary>
    /// The number of dictionary entries in the sample document used to measure allocation.
    /// </summary>
    private const int SampleEntryCount = 500;

    /// <summary>
    /// The number of values in the lists that measure what reading an enumeration value by name allocates.
    /// </summary>
    private const int EnumValueCount = 1_000;

    /// <summary>
    /// The names of the members of <see cref="Level" />, in the order of their values.
    /// </summary>
    private static readonly string[] LevelNames = ["Low", "Medium", "High"];

    /// <summary>
    /// Verifies that tokenizing a document with <see cref="Utf8BencodeReader" /> performs no per-token heap
    /// allocation beyond the container frame list, so the reader's cost is independent of document size for a flat
    /// document.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Utf8BencodeReader_WhenTokenizingDocument_ShouldNotAllocatePerToken()
    {
        byte[] bytes = BuildFlatDictionary(SampleEntryCount);

        _ = Tokenize(bytes);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = Tokenize(bytes);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsGreaterThan(SampleEntryCount, count, "The reader produced too few tokens to be a meaningful measurement.");
        Assert.IsLessThan(512, allocated, $"Tokenizing a {bytes.Length}-byte document allocated {allocated} bytes; the lexical reader should not allocate per token.");
    }

    /// <summary>
    /// Verifies that parsing and disposing a document allocates no more for five hundred entries than for five, so the
    /// document's rows, like its copy of the source, come from a buffer the next document reuses.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeDocument_WhenParsedAndDisposed_ShouldNotAllocatePerRow()
    {
        static void Parse(byte[] bytes)
        {
            using var document = BencodeDocument.Parse(bytes);
            _ = document.RootElement;
        }

        byte[] few = BuildFlatDictionary(5);
        byte[] many = BuildFlatDictionary(SampleEntryCount);

        long fewAllocated = MeasureMinimum(() => Parse(few));
        long manyAllocated = MeasureMinimum(() => Parse(many));

        Assert.IsLessThan(256, manyAllocated - fewAllocated, $"Parsing {SampleEntryCount} entries allocated {manyAllocated} bytes, and five {fewAllocated}; a document should allocate nothing per row.");
    }

    /// <summary>
    /// Verifies that reading a list of dictionaries that repeat the same keys into a node tree decodes each key once,
    /// however many dictionaries hold it, so that the dictionaries share its string.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeNode_WhenParsingRepeatedKeys_ShouldDecodeEachKeyOnce()
    {
        BencodeArray items = BencodeNode.Parse(BuildItemsDocument(SampleEntryCount))!["Items"]!.AsArray();
        string[] first = [.. items[0]!.AsObject().Keys];

        for (int i = 1; i < items.Count; i++)
        {
            string[] keys = [.. items[i]!.AsObject().Keys];
            for (int k = 0; k < first.Length; k++)
                Assert.AreSame(first[k], keys[k], $"The key {first[k]} of dictionary {i}.");
        }
    }

    /// <summary>
    /// Verifies that reading and writing a node tree allocates less for its dictionaries than the hash tables their keys
    /// would take, so a tree that is only read and written builds no lookup for its keys.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeNode_WhenParsedAndWritten_ShouldNotBuildALookupForEachDictionary()
    {
        byte[] bytes = BuildItemsDocument(SampleEntryCount);
        var output = new ArrayBufferWriter<byte>(1 << 20);

        long allocated = MeasureMinimum(() =>
        {
            output.ResetWrittenCount();
            BencodeNode.Parse(bytes)!.WriteTo(new Utf8BencodeWriter(output));
        });
        long lookups = MeasureMinimum(() =>
        {
            for (int i = 0; i < SampleEntryCount; i++)
                _ = new Dictionary<string, BencodeNode?>(StringComparer.Ordinal) { ["Flag"] = null, ["Id"] = null, ["Name"] = null };
        });

        // A row's nodes and values take some 300 bytes, and its lookup 216 more.
        Assert.IsLessThan((SampleEntryCount * 340) + 4_096, allocated, $"Reading and writing {SampleEntryCount} dictionaries allocated {allocated} bytes; their lookups alone would take {lookups}.");
    }

    /// <summary>
    /// Verifies that serializing a dictionary stays within the recorded allocation baseline relative to the produced
    /// document size, pinning the pooled dictionary-frame buffering and range-based key handling.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeSerializer_WhenSerializing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = BuildFlatDictionary(SampleEntryCount);
        Dictionary<string, long> model = BencodeSerializer.Deserialize<Dictionary<string, long>>(bytes);

        long allocated = Measure(() => { _ = BencodeSerializer.Serialize(model); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 12);
    }

    /// <summary>
    /// Verifies that deserializing a dictionary stays within the recorded allocation baseline relative to the input
    /// size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeSerializer_WhenDeserializing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = BuildFlatDictionary(SampleEntryCount);

        long allocated = Measure(() => { _ = BencodeSerializer.Deserialize<Dictionary<string, long>>(bytes); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 28);
    }

    /// <summary>
    /// Verifies that deserializing a list of dictionaries into POCO instances - the compiled-accessor, slot-buffered
    /// metadata path - stays within the recorded allocation baseline relative to the input size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeSerializer_WhenDeserializingObjectRows_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = BuildItemsDocument(SampleEntryCount);

        long allocated = Measure(() => { _ = BencodeSerializer.Deserialize<ItemsModel>(bytes); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 12);
    }

    /// <summary>
    /// Verifies that serializing a list of POCO instances stays within the recorded allocation baseline relative to
    /// the produced document size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeSerializer_WhenSerializingObjectRows_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = BuildItemsDocument(SampleEntryCount);
        ItemsModel model = BencodeSerializer.Deserialize<ItemsModel>(bytes);

        long allocated = Measure(() => { _ = BencodeSerializer.Serialize(model); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 17);
    }

    /// <summary>
    /// Verifies that writing dictionaries whose keys arrive out of order allocates nothing per dictionary, so sorting
    /// each dictionary into canonical key order allocates no comparison once the writer reuses its frames.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Utf8BencodeWriter_WhenSortingDictionaryKeys_ShouldNotAllocatePerDictionary()
    {
        long few = MeasureUnsortedDictionaries(16);
        long many = MeasureUnsortedDictionaries(1_016);

        Assert.IsLessThan(1_024, many - few, $"Writing 1,000 more dictionaries with unsorted keys allocated {many - few} more bytes; sorting a dictionary's keys should not allocate.");
    }

    /// <summary>
    /// Verifies that reading enumeration values written by name allocates nothing per value beyond what reading as many
    /// integers allocates, so that a byte string that is a member's name binds without being decoded into a string.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeSerializer_WhenDeserializingEnumNames_ShouldNotAllocatePerValue()
    {
        byte[] names = BuildList(EnumValueCount, static i => $"{LevelNames[i % 3].Length}:{LevelNames[i % 3]}");
        byte[] integers = BuildList(EnumValueCount, static i => $"i{i % 3}e");

        long namesAllocated = MeasureMinimum(() => { _ = BencodeSerializer.Deserialize<List<Level>>(names); });
        long integersAllocated = MeasureMinimum(() => { _ = BencodeSerializer.Deserialize<List<int>>(integers); });

        Assert.IsLessThan(1_024, namesAllocated - integersAllocated, $"Reading {EnumValueCount} enumeration names allocated {namesAllocated - integersAllocated} bytes more than reading as many integers; a name should bind without allocating.");
    }

    /// <summary>
    /// Verifies that serializing objects to a buffer writer - a list of POCO rows, and a graph of nested objects, lists
    /// and dictionaries written out of key order - allocates nothing per call once the writer state, write state and
    /// pooled buffers are cached, so two hundred more calls allocate no more than ten. The test is inconclusive in a
    /// build without optimizations, whose code boxes each value the engine tests for null (bslater/bodu#1411).
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void BencodeSerializer_WhenSerializingToBufferWriter_ShouldNotAllocatePerCall()
    {
        OptimizedCode.Require(typeof(BencodeSerializer).Assembly);

        ItemsModel rows = BencodeSerializer.Deserialize<ItemsModel>(BuildItemsDocument(SampleEntryCount));
        var graph = new GraphModel
        {
            Name = "graph",
            Counters = new Dictionary<string, int>(StringComparer.Ordinal) { ["views"] = 120_394, ["orders"] = 4_211, ["returns"] = 97 },
            Children = Enumerable.Range(0, 50).Select(i => new GraphModel { Name = "child", Size = new GraphSize(i, i + 1), Tags = ["b", "a"] }).ToList(),
        };
        var output = new ArrayBufferWriter<byte>(1 << 20);

        long rowsFew = MeasureSerializeCalls(output, rows, 10);
        long rowsMany = MeasureSerializeCalls(output, rows, 210);
        long graphFew = MeasureSerializeCalls(output, graph, 10);
        long graphMany = MeasureSerializeCalls(output, graph, 210);

        Assert.IsLessThan(512, rowsMany - rowsFew, $"Two hundred more serializations of {SampleEntryCount} rows allocated {rowsMany - rowsFew} more bytes; a serialization should allocate nothing per call.");
        Assert.IsLessThan(512, graphMany - graphFew, $"Two hundred more serializations of a graph allocated {graphMany - graphFew} more bytes; a serialization should allocate nothing per call.");
    }

    /// <summary>
    /// Measures the bytes allocated by serializing a value a number of times into a destination reset before each call,
    /// after warm-up calls.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="output">The destination.</param>
    /// <param name="value">The value.</param>
    /// <param name="calls">The number of measured calls.</param>
    /// <returns>The bytes allocated on the current thread by the measured calls.</returns>
    private static long MeasureSerializeCalls<T>(ArrayBufferWriter<byte> output, T value, int calls)
    {
        for (int i = 0; i < 3; i++)
        {
            output.ResetWrittenCount();
            BencodeSerializer.Serialize(output, value);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < calls; i++)
        {
            output.ResetWrittenCount();
            BencodeSerializer.Serialize(output, value);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// Builds a Bencode list of <paramref name="count" /> values, each written by <paramref name="value" />.
    /// </summary>
    /// <param name="count">The number of values.</param>
    /// <param name="value">Writes the Bencode text of the value at an index.</param>
    /// <returns>The Bencode bytes.</returns>
    private static byte[] BuildList(int count, Func<int, string> value)
    {
        var sb = new StringBuilder("l");
        for (int i = 0; i < count; i++)
            sb.Append(value(i));

        sb.Append('e');
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Builds a canonical flat Bencode dictionary of <paramref name="count" /> integer entries with zero-padded,
    /// bytewise-sorted keys.
    /// </summary>
    /// <param name="count">The number of entries.</param>
    /// <returns>The Bencode bytes.</returns>
    private static byte[] BuildFlatDictionary(int count)
    {
        var sb = new StringBuilder("d");
        for (int i = 0; i < count; i++)
            sb.Append("4:k").Append(i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)).Append('i').Append(i).Append('e');

        sb.Append('e');
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Builds a Bencode document holding a list of <paramref name="count" /> small dictionaries, each binding to one
    /// POCO instance.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    /// <returns>The Bencode bytes.</returns>
    private static byte[] BuildItemsDocument(int count)
    {
        var sb = new StringBuilder("d5:Itemsl");
        for (int i = 0; i < count; i++)
        {
            string name = "item" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            sb.Append("d4:Flagi").Append(i % 2).Append("e2:Idi").Append(i).Append("e4:Name").Append(name.Length).Append(':').Append(name).Append('e');
        }

        sb.Append("ee");
        return Encoding.Latin1.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Measures the bytes allocated by writing a list of <paramref name="count" /> dictionaries whose keys are written
    /// out of order, after a warm-up write of the same list into the same destination.
    /// </summary>
    /// <param name="count">The number of dictionaries.</param>
    /// <returns>The bytes allocated on the current thread by the measured write.</returns>
    private static long MeasureUnsortedDictionaries(int count)
    {
        var output = new ArrayBufferWriter<byte>((count * 32) + 64);
        WriteUnsortedDictionaries(output, count);
        output.ResetWrittenCount();

        long before = GC.GetAllocatedBytesForCurrentThread();
        WriteUnsortedDictionaries(output, count);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// Writes a list of <paramref name="count" /> dictionaries, each with the key <c>b</c> written before the key
    /// <c>a</c>, so every dictionary is sorted when it closes.
    /// </summary>
    /// <param name="output">The destination.</param>
    /// <param name="count">The number of dictionaries.</param>
    private static void WriteUnsortedDictionaries(IBufferWriter<byte> output, int count)
    {
        var writer = new Utf8BencodeWriter(output);
        writer.WriteStartList();
        for (int i = 0; i < count; i++)
        {
            writer.WriteStartDictionary();
            writer.WriteInteger("b"u8, i);
            writer.WriteInteger("a"u8, i);
            writer.WriteEndDictionary();
        }

        writer.WriteEndList();
    }

    /// <summary>
    /// Tokenizes a document with <see cref="Utf8BencodeReader" /> without decoding values, returning the token count.
    /// </summary>
    /// <param name="bytes">The Bencode bytes to tokenize.</param>
    /// <returns>The number of tokens read.</returns>
    private static int Tokenize(byte[] bytes)
    {
        var reader = new Utf8BencodeReader(bytes);
        int count = 0;
        while (reader.Read())
            count++;

        return count;
    }

    /// <summary>
    /// Asserts that an operation's allocation stays within <paramref name="multiple" /> times the input size.
    /// </summary>
    /// <param name="allocated">The measured bytes allocated.</param>
    /// <param name="inputLength">The input size in bytes.</param>
    /// <param name="multiple">The allowed allocation multiple of the input size.</param>
    private static void AssertWithinBaseline(long allocated, int inputLength, int multiple)
    {
        long limit = (long)inputLength * multiple;
        Assert.IsLessThan(limit, allocated, $"The operation allocated {allocated} bytes for a {inputLength}-byte input, exceeding the recorded baseline of {limit} bytes ({multiple}x).");
    }

    /// <summary>
    /// Measures the managed bytes allocated by running <paramref name="action" /> once, after a warm-up run that
    /// absorbs one-time JIT and static-initialization costs.
    /// </summary>
    /// <param name="action">The operation to measure.</param>
    /// <returns>The bytes allocated on the current thread by a single run.</returns>
    private static long Measure(Action action)
    {
        action();
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// Measures the fewest managed bytes any of several runs of <paramref name="action" /> allocates, after a warm-up
    /// run that absorbs one-time JIT and static-initialization costs.
    /// </summary>
    /// <param name="action">The operation to measure.</param>
    /// <returns>The bytes allocated on the current thread by the run that allocated the least.</returns>
    /// <remarks>
    /// A run that finds the shared array pool trimmed, as a full collection under memory pressure trims it, rents its
    /// buffers afresh and so allocates them once more. The fewest bytes any run allocated leaves such a run out, which
    /// an allocation made for every value, made by every run, cannot be.
    /// </remarks>
    private static long MeasureMinimum(Action action)
    {
        const int Runs = 5;
        action();

        long fewest = long.MaxValue;
        for (int i = 0; i < Runs; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            action();
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return fewest;
    }

    /// <summary>
    /// An enumeration read by name in the allocation measurements.
    /// </summary>
    private enum Level
    {
        /// <summary>
        /// The low level.
        /// </summary>
        Low,

        /// <summary>
        /// The medium level.
        /// </summary>
        Medium,

        /// <summary>
        /// The high level.
        /// </summary>
        High,
    }

    /// <summary>
    /// The root model for the POCO allocation baselines.
    /// </summary>
    private sealed class ItemsModel
    {
        /// <summary>
        /// Gets or sets the item rows.
        /// </summary>
        /// <value>The item rows.</value>
        public List<ItemModel> Items { get; set; } = [];
    }

    /// <summary>
    /// A graph of nested objects, lists and dictionaries, with members declared out of key order.
    /// </summary>
    private sealed class GraphModel
    {
        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the counters, written with their keys sorted.
        /// </summary>
        /// <value>The counters.</value>
        public Dictionary<string, int>? Counters { get; set; }

        /// <summary>
        /// Gets or sets the size.
        /// </summary>
        /// <value>The size.</value>
        public GraphSize? Size { get; set; }

        /// <summary>
        /// Gets or sets the tags.
        /// </summary>
        /// <value>The tags.</value>
        public List<string>? Tags { get; set; }

        /// <summary>
        /// Gets or sets the children.
        /// </summary>
        /// <value>The children.</value>
        public List<GraphModel>? Children { get; set; }
    }

    /// <summary>
    /// A positional record whose members are declared out of key order.
    /// </summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    private sealed record GraphSize(int Width, int Height);

    /// <summary>
    /// A single POCO row bound from a list-of-dictionaries entry.
    /// </summary>
    private sealed class ItemModel
    {
        /// <summary>
        /// Gets or sets the flag.
        /// </summary>
        /// <value>The flag.</value>
        public long Flag { get; set; }

        /// <summary>
        /// Gets or sets the identifier.
        /// </summary>
        /// <value>The identifier.</value>
        public long Id { get; set; }

        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }
    }
}
