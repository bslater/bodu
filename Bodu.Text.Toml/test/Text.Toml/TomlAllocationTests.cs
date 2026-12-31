// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlAllocationTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Test.Diagnostics;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Characterizes the managed-heap allocation profile of every principal read and write path, recording a baseline that
/// allocation regressions and a future flat-model redesign can be measured against. Two contracts are pinned exactly -
/// the lexical reader and read-only element lookup allocate nothing - while the materializing pipelines are bounded by a
/// generous multiple of the input size.
/// </summary>
/// <remarks>
/// <para>
/// Allocation counts from <see cref="GC.GetAllocatedBytesForCurrentThread" /> are independent of CPU speed, so these
/// bounds are stable across machines. Each measurement runs the operation once to absorb one-time JIT and cache
/// initialization, then measures a second run.
/// </para>
/// <para>
/// The multiplier bounds are deliberately loose: they exist to catch order-of-magnitude regressions and to document the
/// current baseline. The structural parser keeps its workspace per thread, rents its row store and its store of escaped
/// keys from the shared pools, and packs every scalar into a row that holds no reference - value types unboxed, and a
/// string as the source span of its content - so the rows go back to the pool as they are. <c>TomlDocument.Parse</c>
/// takes those buffers and a pooled copy of the source and decodes neither a string nor a key until one is asked for, so
/// a parse allocates the document alone. The serializer and the mutable node DOM read through a reader that walks the
/// parser's buffers in place and returns them when the read ends, so what they allocate is what they build: the bound
/// objects with their strings, and the nodes, whose scalars hold their values unboxed.
/// </para>
/// </remarks>
[TestClass]
public sealed class TomlAllocationTests
{
    /// <summary>
    /// The number of bare key/value lines in the sample document used to measure allocation.
    /// </summary>
    private const int SampleLineCount = 500;

    /// <summary>
    /// The number of values in the arrays that measure what reading an enumeration value by name allocates.
    /// </summary>
    private const int EnumValueCount = 1_000;

    /// <summary>
    /// The names of the members of <see cref="Level" />, in the order of their values.
    /// </summary>
    private static readonly string[] LevelNames = ["Low", "Medium", "High"];

    /// <summary>
    /// Verifies that tokenizing a contiguous document with <see cref="Utf8TomlReader" /> performs no per-token heap
    /// allocation, so the lexical reader's cost is independent of document size for a flat document.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Utf8TomlReader_WhenTokenizingContiguousDocument_ShouldNotAllocatePerToken()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));

        _ = TokenizeSpan(bytes);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int count = TokenizeSpan(bytes);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsGreaterThan(SampleLineCount, count, "The reader produced too few tokens to be a meaningful measurement.");
        Assert.IsLessThan(512, allocated, $"Tokenizing a {bytes.Length}-byte contiguous document allocated {allocated} bytes; the lexical reader should not allocate per token.");
    }

    /// <summary>
    /// Verifies that tokenizing a multi-segment <see cref="ReadOnlySequence{T}" /> copies the input into a single
    /// contiguous buffer exactly once, documenting that the reader does not yet read across segments without copying.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Utf8TomlReader_WhenTokenizingMultiSegmentSequence_ShouldCopyInputOnce()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));
        ReadOnlySequence<byte> sequence = BuildSegmented(bytes, chunkSize: 64);

        _ = TokenizeSequence(sequence);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = TokenizeSequence(sequence);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsGreaterThanOrEqualTo(bytes.Length, allocated, $"A multi-segment sequence of {bytes.Length} bytes allocated only {allocated} bytes; a contiguous copy of the input was expected.");
        Assert.IsLessThan(bytes.Length * 4L, allocated, $"Tokenizing the multi-segment sequence allocated {allocated} bytes, more than the single contiguous copy expected.");
    }

    /// <summary>
    /// Verifies that parsing a document into a <see cref="TomlDocument" /> stays within the recorded allocation baseline
    /// relative to the input size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlDocument_WhenParsing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));

        long allocated = Measure(() =>
        {
            using var document = TomlDocument.Parse(bytes);
            _ = document.RootElement;
        });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 11);
    }

    /// <summary>
    /// Verifies that parsing a string-valued document into a <see cref="TomlDocument" /> without reading the values
    /// stays within the recorded allocation baseline, confirming string scalars are not decoded at parse time but only
    /// when read.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlDocument_WhenParsingStringValuesWithoutReading_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildStringDocument(SampleLineCount));

        long allocated = Measure(() =>
        {
            using var document = TomlDocument.Parse(bytes);
            _ = document.RootElement;
        });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 8);
    }

    /// <summary>
    /// Verifies that reading values out of a parsed <see cref="TomlDocument" /> through its element views performs no
    /// heap allocation, confirming the flat row index is exposed without materializing node objects.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlDocument_WhenLookingUpProperties_ShouldNotAllocate()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));
        string[] keys = BuildKeys(SampleLineCount);
        using var document = TomlDocument.Parse(bytes);

        _ = SumByLookup(document, keys);
        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = SumByLookup(document, keys);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsLessThan(512, allocated, $"Looking up {keys.Length} properties allocated {allocated} bytes; element views should not allocate on read.");
    }

    /// <summary>
    /// Verifies that parsing an array of tables whose tables repeat the same keys allocates nothing per key beyond the
    /// document's rows, so four hundred more tables of four keys cost nothing at all: each key is decoded once per parse
    /// and shared by every row it names, and the rows and decoded keys are rented from the shared pools.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlDocument_WhenParsingRepeatedKeys_ShouldAllocateNothingPerKeyBeyondTheRows()
    {
        static void Parse(byte[] bytes)
        {
            using var document = TomlDocument.Parse(bytes);
            _ = document.RootElement;
        }

        byte[] fewBytes = BuildItemsKeysDocument(10);
        byte[] manyBytes = BuildItemsKeysDocument(410);
        long few = Measure(() => Parse(fewBytes));
        long many = Measure(() => Parse(manyBytes));

        Assert.IsLessThan(1_024, many - few, $"Parsing 400 more tables of repeated keys allocated {many - few} bytes beyond their rows; a repeated key should not allocate.");
    }

    /// <summary>
    /// Verifies that reading an array of tables whose tables repeat the same keys through a
    /// <see cref="TomlDocumentReader" />, the serializer's and the node tree's path, allocates nothing per key beyond the
    /// rows the reader parses.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlDocumentReader_WhenReadingRepeatedKeys_ShouldAllocateNothingPerKeyBeyondTheRows()
    {
        static void Read(byte[] bytes)
        {
            var reader = new TomlDocumentReader(bytes);
            while (reader.Read())
            {
            }
        }

        long few = MeasureBeyondRows(BuildItemsKeysDocument(10), Read);
        long many = MeasureBeyondRows(BuildItemsKeysDocument(410), Read);

        Assert.IsLessThan(1_024, many - few, $"Reading 400 more tables of repeated keys allocated {many - few} bytes beyond their rows; a repeated key should not allocate.");
    }

    /// <summary>
    /// Verifies that parsing a document into a mutable <see cref="TomlNode" /> tree stays within the recorded allocation
    /// baseline relative to the input size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlNode_WhenParsing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));

        long allocated = Measure(() => { _ = TomlNode.Parse(bytes); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 30);
    }

    /// <summary>
    /// Verifies that writing a mutable <see cref="TomlNode" /> tree back to TOML stays within the recorded allocation
    /// baseline relative to the input size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlNode_WhenWriting_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));
        TomlNode node = TomlNode.Parse(bytes)!;

        long allocated = Measure(() => { _ = node.ToUtf8Bytes(); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 4);
    }

    /// <summary>
    /// Verifies that writing a <see cref="TomlNode" /> tree to a new writer allocates nothing for each row of an array
    /// of tables, so that a document is rendered as it is written rather than buffered as a second tree.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlNode_WhenWritingArrayOfTablesToAWriter_ShouldNotAllocatePerRow()
    {
        var output = new ArrayBufferWriter<byte>(1 << 20);

        AssertWritesRowsWithoutAllocating(bytes => TomlNode.Parse(bytes)!, node =>
        {
            output.ResetWrittenCount();
            node.WriteTo(new Utf8TomlWriter(output));
        });
    }

    /// <summary>
    /// Verifies that serializing a <see cref="TomlNode" /> tree allocates nothing for each row of an array of tables,
    /// so that the array is written as its rows arrive rather than buffered until it ends.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlSerializer_WhenSerializingNodeWithArrayOfTables_ShouldNotAllocatePerRow()
    {
        var output = new ArrayBufferWriter<byte>(1 << 20);

        AssertWritesRowsWithoutAllocating(bytes => TomlNode.Parse(bytes)!, node =>
        {
            output.ResetWrittenCount();
            TomlSerializer.Serialize(output, node);
        });
    }

    /// <summary>
    /// Verifies that writing a <see cref="TomlDocument" /> to a writer allocates nothing for each row of an array of
    /// tables, so that the document is rendered as it is written rather than buffered as a second tree.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlDocument_WhenWritingArrayOfTablesToAWriter_ShouldNotAllocatePerRow()
    {
        var output = new ArrayBufferWriter<byte>(1 << 20);

        AssertWritesRowsWithoutAllocating(bytes => TomlDocument.Parse(bytes), document =>
        {
            output.ResetWrittenCount();
            document.RootElement.WriteTo(new Utf8TomlWriter(output));
        });
    }

    /// <summary>
    /// Verifies that serializing a <see cref="TomlDocument" /> allocates nothing for each row of an array of tables, so
    /// that the array is written as its rows arrive rather than buffered until it ends.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlSerializer_WhenSerializingDocumentWithArrayOfTables_ShouldNotAllocatePerRow()
    {
        var output = new ArrayBufferWriter<byte>(1 << 20);

        AssertWritesRowsWithoutAllocating(bytes => TomlDocument.Parse(bytes), document =>
        {
            output.ResetWrittenCount();
            TomlSerializer.Serialize(output, document);
        });
    }

    /// <summary>
    /// Verifies that deserializing a document into a dictionary stays within the recorded allocation baseline relative
    /// to the input size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlSerializer_WhenDeserializing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));

        long allocated = Measure(() => { _ = TomlSerializer.Deserialize<Dictionary<string, long>>(bytes); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 36);
    }

    /// <summary>
    /// Verifies that serializing a dictionary to TOML text stays within the recorded allocation baseline relative to the
    /// input size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlSerializer_WhenSerializing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));
        Dictionary<string, long> model = TomlSerializer.Deserialize<Dictionary<string, long>>(bytes);

        long allocated = Measure(() => { _ = TomlSerializer.Serialize(model); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 40);
    }

    /// <summary>
    /// Verifies that deserializing an array of tables into POCO instances - the compiled-accessor metadata path -
    /// stays within the recorded allocation baseline relative to the input size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlSerializer_WhenDeserializingObjectRows_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildItemsDocument(SampleLineCount));

        long allocated = Measure(() => { _ = TomlSerializer.Deserialize<ItemsModel>(bytes); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 18);
    }

    /// <summary>
    /// Verifies that serializing a list of POCO instances - the compiled-accessor metadata path - stays within the
    /// recorded allocation baseline relative to the produced document size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlSerializer_WhenSerializingObjectRows_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildItemsDocument(SampleLineCount));
        ItemsModel model = TomlSerializer.Deserialize<ItemsModel>(bytes);

        long allocated = Measure(() => { _ = TomlSerializer.Serialize(model); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 30);
    }

    /// <summary>
    /// Verifies that reading enumeration values written by name allocates nothing per value beyond what reading as many
    /// integers allocates, so that a string without escapes that is a member's name binds without being decoded into a
    /// string.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TomlSerializer_WhenDeserializingEnumNames_ShouldNotAllocatePerValue()
    {
        byte[] names = Encoding.UTF8.GetBytes(BuildArrayDocument(EnumValueCount, static i => $"\"{LevelNames[i % 3]}\""));
        byte[] integers = Encoding.UTF8.GetBytes(BuildArrayDocument(EnumValueCount, static i => (i % 3).ToString(CultureInfo.InvariantCulture)));

        long namesAllocated = MeasureMinimum(() => { _ = TomlSerializer.Deserialize<LevelsModel>(names); });
        long integersAllocated = MeasureMinimum(() => { _ = TomlSerializer.Deserialize<IntegersModel>(integers); });

        Assert.IsLessThan(1_024, namesAllocated - integersAllocated, $"Reading {EnumValueCount} enumeration names allocated {namesAllocated - integersAllocated} bytes more than reading as many integers; a name should bind without allocating.");
    }

    /// <summary>
    /// Verifies that serializing an object of scalar members into a reused buffer writer allocates nothing once the
    /// thread has written a document: the writer's state and the write stack are reused, and each member's key was
    /// encoded once. The test is inconclusive in a build without optimizations, whose code boxes each value the engine
    /// tests for null (bslater/bodu#1411).
    /// </summary>
    [TestMethod]
    public void TomlSerializer_WhenSerializingAnObjectToABufferWriter_ShouldNotAllocate()
    {
        OptimizedCode.Require(typeof(TomlSerializer).Assembly);

        var model = new FlatModel { Id = "rec-1", Name = "storage", Count = 42, Size = 9_876_543_210, Ratio = 0.25, Enabled = true, Level = Level.High, Rating = 4 };
        var buffer = new ArrayBufferWriter<byte>(4096);

        long allocated = MeasurePerCall(() =>
        {
            buffer.ResetWrittenCount();
            TomlSerializer.Serialize(buffer, model);
        });

        Assert.AreEqual(0, allocated, $"Serializing a flat object allocated {allocated} bytes per call.");
    }

    /// <summary>
    /// Verifies that serializing rows of objects, each with a nested table, a dictionary and inline arrays, into a
    /// reused buffer writer allocates nothing per value, written as arrays of tables and sections as they arrive. The
    /// test is inconclusive in a build without optimizations, whose code boxes each value the engine tests for null
    /// (bslater/bodu#1411).
    /// </summary>
    [TestMethod]
    public void TomlSerializer_WhenSerializingNestedRowsToABufferWriter_ShouldNotAllocate()
    {
        OptimizedCode.Require(typeof(TomlSerializer).Assembly);

        var model = new RowsModel
        {
            Rows = [.. Enumerable.Range(0, 200).Select(i => new RowModel
            {
                Name = "row " + i.ToString(CultureInfo.InvariantCulture),
                Tags = ["a", "b"],
                Sizes = [i, i + 1, i + 2],
                Attributes = new Dictionary<string, string> { ["color"] = "blue", ["key with space"] = "x" },
                Child = new ItemModel { Id = i, Name = "child", Flag = i % 2 == 0 },
            })],
        };
        var buffer = new ArrayBufferWriter<byte>(1 << 16);

        long allocated = MeasurePerCall(() =>
        {
            buffer.ResetWrittenCount();
            TomlSerializer.Serialize(buffer, model);
        });

        Assert.AreEqual(0, allocated, $"Serializing 200 nested rows allocated {allocated} bytes per call.");
    }

    /// <summary>
    /// Builds a TOML document whose key <c>Values</c> holds an array of <paramref name="count" /> values, each written by
    /// <paramref name="value" />.
    /// </summary>
    /// <param name="count">The number of values.</param>
    /// <param name="value">Writes the TOML text of the value at an index.</param>
    /// <returns>The TOML text.</returns>
    private static string BuildArrayDocument(int count, Func<int, string> value)
    {
        var sb = new StringBuilder("Values = [");
        for (int i = 0; i < count; i++)
            sb.Append(i == 0 ? string.Empty : ", ").Append(value(i));

        sb.Append("]\n");
        return sb.ToString();
    }

    /// <summary>
    /// Builds a TOML document of <paramref name="count" /> array-of-table rows, each binding to one POCO instance.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    /// <returns>The TOML text.</returns>
    private static string BuildItemsDocument(int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            sb.Append("[[Items]]\n");
            sb.Append("Id = ").Append(i).Append('\n');
            sb.Append("Name = \"item").Append(i).Append("\"\n");
            sb.Append("Flag = ").Append(i % 2 == 0 ? "true" : "false").Append('\n');
        }

        return sb.ToString();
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
    /// A model holding an array of <see cref="Level" /> values, read by name.
    /// </summary>
    private sealed class LevelsModel
    {
        /// <summary>
        /// Gets or sets the values.
        /// </summary>
        /// <value>The values.</value>
        public List<Level>? Values { get; set; }
    }

    /// <summary>
    /// A model holding an array of integers, the counterpart of <see cref="LevelsModel" /> whose values allocate
    /// nothing when read.
    /// </summary>
    private sealed class IntegersModel
    {
        /// <summary>
        /// Gets or sets the values.
        /// </summary>
        /// <value>The values.</value>
        public List<int>? Values { get; set; }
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
    /// A single POCO row bound from an array-of-tables entry.
    /// </summary>
    private sealed class ItemModel
    {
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

        /// <summary>
        /// Gets or sets the flag.
        /// </summary>
        /// <value>The flag.</value>
        public bool Flag { get; set; }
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
    /// Asserts that writing a document of 410 rows of an array of tables allocates as much as writing one of 10.
    /// </summary>
    /// <typeparam name="T">The type of the document model.</typeparam>
    /// <param name="parse">The parse that builds the model to write.</param>
    /// <param name="write">The write to measure.</param>
    private static void AssertWritesRowsWithoutAllocating<T>(Func<byte[], T> parse, Action<T> write)
    {
        T fewRows = parse(BuildItemsTextDocument(10));
        T manyRows = parse(BuildItemsTextDocument(410));

        long few = MeasureMinimum(() => write(fewRows));
        long many = MeasureMinimum(() => write(manyRows));

        Assert.IsLessThan(1_024, many - few, $"Writing 400 more rows allocated {many - few} bytes; a row should not allocate.");
    }

    /// <summary>
    /// Builds a TOML document of <paramref name="count" /> array-of-table rows that repeat the same four keys, the
    /// header's among them, with integer and Boolean values, so that parsing it decodes no string but its keys.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    /// <returns>The UTF-8 TOML bytes.</returns>
    private static byte[] BuildItemsKeysDocument(int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
            sb.Append("[[Items]]\nId = ").Append(i).Append("\nCode = ").Append(i * 7).Append("\nFlag = ").Append(i % 2 == 0 ? "true" : "false").Append('\n');

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Builds a TOML document of <paramref name="count" /> array-of-table rows that each hold an integer, a string and
    /// an array of strings, all of it text a writer can copy as it is.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    /// <returns>The UTF-8 TOML bytes.</returns>
    private static byte[] BuildItemsTextDocument(int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
            sb.Append("[[Items]]\nId = ").Append(i).Append("\nName = \"item number ").Append(i).Append("\"\nTags = ['web', \"public\"]\n");

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Measures the managed bytes a parse of <paramref name="bytes" /> allocates beyond the row store it keeps, whose
    /// number of rows a separate parse through <see cref="TomlDocumentBuilder" /> gives: a row, and the reference to the
    /// decoded key a reader that owns its store keeps for each row.
    /// </summary>
    /// <param name="bytes">The UTF-8 TOML bytes.</param>
    /// <param name="parse">The parse to measure.</param>
    /// <returns>
    /// The bytes the parse allocates, less the store's size; it differs between documents by what they allocate beyond
    /// their rows, since the arrays' own headers are the same for every document.
    /// </returns>
    private static long MeasureBeyondRows(byte[] bytes, Action<byte[]> parse)
    {
        long rows = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth).Parse(bytes).Length;
        return Measure(() => parse(bytes)) - (rows * (Unsafe.SizeOf<TomlReaderRow>() + IntPtr.Size));
    }

    /// <summary>
    /// Measures the managed bytes allocated by running <paramref name="action" /> once, after a warm-up run that absorbs
    /// one-time JIT and static-initialization costs.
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
    /// Runs an operation enough times to absorb one-time initialization and returns what each later run allocates on
    /// the calling thread, on average.
    /// </summary>
    /// <param name="action">The operation to measure.</param>
    /// <returns>The bytes allocated per run.</returns>
    private static long MeasurePerCall(Action action)
    {
        const int Runs = 64;
        for (int i = 0; i < 8; i++)
            action();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Runs; i++)
            action();

        return (GC.GetAllocatedBytesForCurrentThread() - before) / Runs;
    }

    /// <summary>
    /// Tokenizes a contiguous source with <see cref="Utf8TomlReader" /> without decoding values, returning the token
    /// count.
    /// </summary>
    /// <param name="bytes">The UTF-8 source to tokenize.</param>
    /// <returns>The number of tokens read.</returns>
    private static int TokenizeSpan(byte[] bytes)
    {
        var reader = new Utf8TomlReader(bytes, new TomlReaderOptions { SpecVersion = TomlSpecVersion.V1_0 });
        int count = 0;
        while (reader.Read())
            count++;

        return count;
    }

    /// <summary>
    /// Tokenizes a multi-segment sequence with <see cref="Utf8TomlReader" /> without decoding values, returning the
    /// token count.
    /// </summary>
    /// <param name="sequence">The UTF-8 source sequence to tokenize.</param>
    /// <returns>The number of tokens read.</returns>
    private static int TokenizeSequence(ReadOnlySequence<byte> sequence)
    {
        var reader = new Utf8TomlReader(in sequence, new TomlReaderOptions { SpecVersion = TomlSpecVersion.V1_0 });
        int count = 0;
        while (reader.Read())
            count++;

        return count;
    }

    /// <summary>
    /// Sums the integer value of every named property by looking each up through the document's element views.
    /// </summary>
    /// <param name="document">The parsed document.</param>
    /// <param name="keys">The property names to look up.</param>
    /// <returns>The sum of the looked-up values.</returns>
    private static long SumByLookup(TomlDocument document, string[] keys)
    {
        long sum = 0;
        foreach (string key in keys)
            sum += document.RootElement.GetProperty(key).GetInt64();

        return sum;
    }

    /// <summary>
    /// Builds the property names <c>key0</c>..<c>key(count-1)</c> matching <see cref="BuildFlatDocument" />.
    /// </summary>
    /// <param name="count">The number of names to build.</param>
    /// <returns>The property names.</returns>
    private static string[] BuildKeys(int count)
    {
        string[] keys = new string[count];
        for (int i = 0; i < count; i++)
            keys[i] = "key" + i.ToString(CultureInfo.InvariantCulture);

        return keys;
    }

    /// <summary>
    /// Splits the source bytes into a multi-segment <see cref="ReadOnlySequence{T}" /> of fixed-size chunks.
    /// </summary>
    /// <param name="bytes">The source bytes to segment.</param>
    /// <param name="chunkSize">The size of each segment.</param>
    /// <returns>The multi-segment sequence over the source.</returns>
    private static ReadOnlySequence<byte> BuildSegmented(byte[] bytes, int chunkSize)
    {
        var first = new Segment(bytes.AsMemory(0, Math.Min(chunkSize, bytes.Length)));
        Segment current = first;
        int offset = chunkSize;
        while (offset < bytes.Length)
        {
            int length = Math.Min(chunkSize, bytes.Length - offset);
            current = current.Append(bytes.AsMemory(offset, length));
            offset += length;
        }

        return new ReadOnlySequence<byte>(first, 0, current, current.Memory.Length);
    }

    /// <summary>
    /// Builds a flat TOML document of <paramref name="lines" /> bare key/value pairs.
    /// </summary>
    /// <param name="lines">The number of key/value lines to emit.</param>
    /// <returns>The TOML source text.</returns>
    private static string BuildFlatDocument(int lines)
    {
        var builder = new StringBuilder(lines * 16);
        for (int i = 0; i < lines; i++)
            builder.Append("key").Append(i).Append(" = ").Append(i).Append('\n');

        return builder.ToString();
    }

    /// <summary>
    /// Builds a flat TOML document of <paramref name="lines" /> bare key/value pairs whose values are quoted strings,
    /// used to measure the read-only document's string handling.
    /// </summary>
    /// <param name="lines">The number of key/value lines to emit.</param>
    /// <returns>The TOML source text.</returns>
    private static string BuildStringDocument(int lines)
    {
        var builder = new StringBuilder(lines * 32);
        for (int i = 0; i < lines; i++)
            builder.Append("key").Append(i).Append(" = \"value ").Append(i).Append(" payload text\"\n");

        return builder.ToString();
    }

    /// <summary>
    /// An object of scalar members of the kinds most records hold.
    /// </summary>
    private sealed class FlatModel
    {
        /// <summary>
        /// Gets or sets the identifier.
        /// </summary>
        /// <value>The identifier.</value>
        public string? Id { get; set; }

        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets a count.
        /// </summary>
        /// <value>The count.</value>
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets a size.
        /// </summary>
        /// <value>The size.</value>
        public long Size { get; set; }

        /// <summary>
        /// Gets or sets a ratio.
        /// </summary>
        /// <value>The ratio.</value>
        public double Ratio { get; set; }

        /// <summary>
        /// Gets or sets a flag.
        /// </summary>
        /// <value>The flag.</value>
        public bool Enabled { get; set; }

        /// <summary>
        /// Gets or sets a level, written by name.
        /// </summary>
        /// <value>The level.</value>
        public Level Level { get; set; }

        /// <summary>
        /// Gets or sets an optional rating.
        /// </summary>
        /// <value>The rating, or <see langword="null" />.</value>
        public int? Rating { get; set; }

        /// <summary>
        /// Gets or sets an optional parent, omitted when <see langword="null" />.
        /// </summary>
        /// <value>The parent, or <see langword="null" />.</value>
        public long? Parent { get; set; }
    }

    /// <summary>
    /// Rows written as an array of tables.
    /// </summary>
    private sealed class RowsModel
    {
        /// <summary>
        /// Gets or sets the rows.
        /// </summary>
        /// <value>The rows.</value>
        public List<RowModel> Rows { get; set; } = [];
    }

    /// <summary>
    /// A row with inline arrays, a dictionary written as a section and a nested table.
    /// </summary>
    private sealed class RowModel
    {
        /// <summary>
        /// Gets or sets the name.
        /// </summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the tags.
        /// </summary>
        /// <value>The tags.</value>
        public List<string> Tags { get; set; } = [];

        /// <summary>
        /// Gets or sets the sizes.
        /// </summary>
        /// <value>The sizes.</value>
        public int[] Sizes { get; set; } = [];

        /// <summary>
        /// Gets or sets the attributes.
        /// </summary>
        /// <value>The attributes.</value>
        public Dictionary<string, string> Attributes { get; set; } = [];

        /// <summary>
        /// Gets or sets the nested table.
        /// </summary>
        /// <value>The nested table.</value>
        public ItemModel? Child { get; set; }
    }

    /// <summary>
    /// A linked <see cref="ReadOnlySequenceSegment{T}" /> used to assemble a multi-segment sequence over an array.
    /// </summary>
    private sealed class Segment
        : ReadOnlySequenceSegment<byte>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Segment" /> class over the supplied memory.
        /// </summary>
        /// <param name="memory">The memory this segment exposes.</param>
        public Segment(ReadOnlyMemory<byte> memory) =>
            Memory = memory;

        /// <summary>
        /// Appends a following segment over the supplied memory and links it after this one.
        /// </summary>
        /// <param name="memory">The memory the next segment exposes.</param>
        /// <returns>The appended segment.</returns>
        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var segment = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = segment;
            return segment;
        }
    }
}
