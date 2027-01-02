// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlAllocationTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Test.Diagnostics;
using Bodu.Text.Serialization;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Characterizes the managed-heap allocation profile of the principal parse and serialize paths, recording a baseline
/// that allocation regressions can be measured against - the same contract <c>TomlAllocationTests</c> and
/// <c>BencodeAllocationTests</c> pin for the sibling packages. The materializing pipelines are bounded by a multiple
/// of the input size.
/// </summary>
/// <remarks>
/// Allocation counts from <see cref="GC.GetAllocatedBytesForCurrentThread" /> are independent of CPU speed, so these
/// bounds are stable across machines. Each measurement runs the operation once to absorb one-time JIT and
/// static-initialization costs, then measures a second run.
/// </remarks>
[TestClass]
public sealed class YamlAllocationTests
{
    /// <summary>
    /// The number of mapping lines in the sample document used to measure allocation.
    /// </summary>
    private const int SampleLineCount = 500;

    /// <summary>
    /// The number of serializer calls measured by the per-value allocation test.
    /// </summary>
    private const int SerializeCallCount = 20;

    /// <summary>
    /// The most runs of <see cref="SerializeCallCount" /> calls the per-value allocation test measures for a row count,
    /// of which it keeps the least.
    /// </summary>
    private const int SerializeMeasureAttempts = 3;

    /// <summary>
    /// Verifies that a parsed node takes forty bytes of row, its anchor and tag being held apart from the row and its
    /// container and alias links sharing the scalar payload, so that a document's rows take forty bytes a node.
    /// </summary>
    [TestMethod]
    public void YamlReaderRow_WhenLaidOut_ShouldTakeFortyBytes()
    {
        Assert.AreEqual(40, Unsafe.SizeOf<YamlReaderRow>());
    }

    /// <summary>
    /// Verifies that parsing a plain-scalar-heavy document into a <see cref="YamlDocument" /> stays within the
    /// recorded allocation baseline relative to the input size, pinning the allocation-free scalar resolver.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlDocument_WhenParsingPlainScalars_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));

        long allocated = Measure(() =>
        {
            using var document = YamlDocument.Parse(bytes);
            _ = document.RootElement;
        });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 40);
    }

    /// <summary>
    /// Verifies that parsing a document of quoted string scalars stays within the recorded allocation baseline
    /// relative to the input size, pinning the single-copy quoted-scalar decode.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlDocument_WhenParsingQuotedScalars_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildQuotedDocument(SampleLineCount));

        long allocated = Measure(() =>
        {
            using var document = YamlDocument.Parse(bytes);
            _ = document.RootElement;
        });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 36);
    }

    /// <summary>
    /// Verifies that parsing a sequence of block mappings that repeat the same keys allocates nothing per key beyond the
    /// document's rows and its copy of the source, so four hundred more mappings of three keys cost only their rows:
    /// each key is decoded once per parse and shared by every row it names.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlDocument_WhenParsingRepeatedKeys_ShouldAllocateNothingPerKeyBeyondTheRows()
    {
        static void Parse(byte[] bytes)
        {
            using var document = YamlDocument.Parse(bytes);
            _ = document.RootElement;
        }

        long few = MeasureBeyondRowsAndSource(BuildItemsKeysDocument(10), Parse);
        long many = MeasureBeyondRowsAndSource(BuildItemsKeysDocument(410), Parse);

        Assert.IsLessThan(1_024, many - few, $"Parsing 400 more mappings of repeated keys allocated {many - few} bytes beyond their rows; a repeated key should not allocate.");
    }

    /// <summary>
    /// Verifies that reading a sequence of block mappings that repeat the same keys through a
    /// <see cref="Utf8YamlReader" />, the serializer's path, allocates nothing per key beyond the rows the reader parses
    /// and its copy of the source.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Utf8YamlReader_WhenReadingRepeatedKeys_ShouldAllocateNothingPerKeyBeyondTheRows()
    {
        static void Read(byte[] bytes)
        {
            var reader = new Utf8YamlReader(bytes);
            while (reader.Read())
            {
            }
        }

        long few = MeasureBeyondRowsAndSource(BuildItemsKeysDocument(10), Read);
        long many = MeasureBeyondRowsAndSource(BuildItemsKeysDocument(410), Read);

        Assert.IsLessThan(1_024, many - few, $"Reading 400 more mappings of repeated keys allocated {many - few} bytes beyond their rows; a repeated key should not allocate.");
    }

    /// <summary>
    /// Verifies that parsing flow mappings whose keys differ in every mapping decodes none of the keys, so the parse
    /// allocates less than a tenth of the strings its keys would take: a key is decoded only when it is read.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlDocument_WhenParsingDistinctFlowMappingKeys_ShouldDecodeNoKey()
    {
        const int Mappings = 300;
        byte[] distinct = BuildFlowKeysDocument(Mappings, distinct: true);

        long distinctBytes = Measure(() =>
        {
            using var document = YamlDocument.Parse(distinct);
        });

        // Every key is five characters, a string of 32 bytes.
        long keyStrings = 3L * Mappings * 32;
        Assert.IsLessThan(keyStrings / 10, distinctBytes, $"Parsing {3 * Mappings} distinct keys allocated {distinctBytes} bytes; their strings would take {keyStrings}.");
    }

    /// <summary>
    /// Verifies that reading every property name of a sequence of flow mappings that repeat their keys through
    /// <see cref="Utf8YamlReader.GetString" /> allocates less than reading the same mappings with keys of the same
    /// length that differ in every mapping, by at least the strings of all the repeated keys, so the reader decodes each
    /// key once.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Utf8YamlReader_WhenReadingRepeatedPropertyNames_ShouldDecodeEachKeyOnce()
    {
        const int Mappings = 300;
        byte[] repeated = BuildFlowKeysDocument(Mappings, distinct: false);
        byte[] distinct = BuildFlowKeysDocument(Mappings, distinct: true);

        static void ReadNames(byte[] bytes)
        {
            var reader = new Utf8YamlReader(bytes);
            while (reader.Read())
            {
                if (reader.TokenType == YamlTokenType.PropertyName)
                    _ = reader.GetString();
            }
        }

        long repeatedBytes = Measure(() => ReadNames(repeated));
        long distinctBytes = Measure(() => ReadNames(distinct));

        // Every key is five characters, a string of 32 bytes, and the repeated document decodes its three keys once, so
        // it saves all but three of the distinct document's key strings; nine tenths of them leave room for noise.
        long repeatedKeyStrings = ((3L * Mappings) - 3) * 32;
        Assert.AreEqual(distinct.Length, repeated.Length);
        Assert.IsGreaterThan(repeatedKeyStrings * 9 / 10, distinctBytes - repeatedBytes, $"Repeating the flow mapping keys saved {distinctBytes - repeatedBytes} bytes; decoding each once saves {repeatedKeyStrings}.");
    }

    /// <summary>
    /// Verifies that writing a parsed document back allocates nothing per key or string, plain or quoted, so that a
    /// document of five hundred more mappings allocates no more than one of ten: each is written from the document's own
    /// bytes.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlDocument_WhenWritten_ShouldNotAllocatePerValue()
    {
        static long MeasureWrite(int count)
        {
            var source = new ArrayBufferWriter<byte>();
            YamlSerializer.Serialize(source, Enumerable.Range(0, count).Select(i => new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["name"] = "item" + i,
                ["address"] = "10.0.0." + i,
                ["note"] = "needs: quotes " + i,
                ["nested"] = new Dictionary<string, string>(StringComparer.Ordinal) { ["city"] = "caf\u00e9", ["empty"] = string.Empty },
            }).ToList());
            using var document = YamlDocument.Parse(source.WrittenSpan);
            var output = new ArrayBufferWriter<byte>(1 << 20);

            return Measure(() =>
            {
                output.ResetWrittenCount();
                document.RootElement.WriteTo(new Utf8YamlWriter(output));
            });
        }

        long few = MeasureWrite(10);
        long many = MeasureWrite(510);

        Assert.IsLessThan(256, many - few, $"Writing 500 more mappings allocated {many - few} more bytes; a key or a string should be written without allocating.");
    }

    /// <summary>
    /// Verifies that deserializing a dictionary stays within the recorded allocation baseline relative to the input
    /// size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlSerializer_WhenDeserializing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));
        string text = Encoding.UTF8.GetString(bytes);

        long allocated = Measure(() => { _ = YamlSerializer.Deserialize<Dictionary<string, long>>(text); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 56);
    }

    /// <summary>
    /// Verifies that deserializing values from a document padded with hundreds of comment and blank lines allocates no
    /// more than deserializing them from the document alone, so the parse's copy of the source, its rows and its decoded
    /// text come from buffers the deserializations reuse.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlSerializer_WhenDeserializingAPaddedDocument_ShouldAllocateNothingForThePadding()
    {
        const string Values = "a: 1\nb: 2\nc: \"three\\tx\"\nd: [4, 5]\n";
        var padded = new StringBuilder();
        for (int i = 0; i < 400; i++)
            padded.Append("# a comment line, which the parse passes over\n\n");

        byte[] small = Encoding.UTF8.GetBytes(Values);
        byte[] large = Encoding.UTF8.GetBytes(padded.Append(Values).ToString());

        long smallBytes = Measure(() => { _ = YamlSerializer.Deserialize<Dictionary<string, object>>(small); });
        long largeBytes = Measure(() => { _ = YamlSerializer.Deserialize<Dictionary<string, object>>(large); });

        Assert.IsLessThan(512, largeBytes - smallBytes, $"A {large.Length}-byte padded document allocated {largeBytes} bytes, and the {small.Length}-byte document alone {smallBytes}; the padding should allocate nothing.");
    }

    /// <summary>
    /// Verifies that serializing a dictionary stays within the recorded allocation baseline relative to the produced
    /// document size.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlSerializer_WhenSerializing_ShouldStayWithinAllocationBaseline()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(BuildFlatDocument(SampleLineCount));
        Dictionary<string, long> model = YamlSerializer.Deserialize<Dictionary<string, long>>(Encoding.UTF8.GetString(bytes))!;

        long allocated = Measure(() => { _ = YamlSerializer.Serialize(model); });

        AssertWithinBaseline(allocated, bytes.Length, multiple: 20);
    }

    /// <summary>
    /// Verifies that serializing rows of objects to a buffer writer allocates nothing per value - five hundred more
    /// rows, each holding plain and quoted strings, a key written quoted, integers of several widths, a floating-point
    /// number, a Boolean, an enumeration, a nullable integer, a sequence, a mapping and a nested object, allocate no
    /// more than ten - and nothing per call, since the writer's state and the serializer's write state are both taken
    /// from the thread's caches. The test is inconclusive in a build without optimizations, whose code boxes each value
    /// the engine tests for null (bslater/bodu#1411).
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlSerializer_WhenSerializingToBufferWriter_ShouldNotAllocatePerValue()
    {
        OptimizedCode.Require(typeof(YamlSerializer).Assembly);

        var output = new ArrayBufferWriter<byte>(1 << 20);

        long few = MeasureSerializeCalls(output, CreateRows(10), SerializeCallCount);
        long many = MeasureSerializeCalls(output, CreateRows(510), SerializeCallCount);

        Assert.IsLessThan(1_024, many - few, $"Serializing 500 more rows {SerializeCallCount} times allocated {many - few} more bytes; a value should be written without allocating.");
        Assert.AreEqual(0, few, $"{SerializeCallCount} serializations of 10 rows allocated {few} bytes; a call should allocate nothing once the thread has written a document.");
    }

    /// <summary>
    /// Measures the bytes allocated by serializing a value a number of times into a destination reset before each call,
    /// after warm-up calls, as the least of up to <see cref="SerializeMeasureAttempts" /> runs.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="output">The destination.</param>
    /// <param name="value">The value.</param>
    /// <param name="calls">The number of measured calls in each run.</param>
    /// <returns>The bytes allocated on the current thread by the run of the measured calls that allocated least.</returns>
    /// <remarks>
    /// An allocation per value or per call appears in every run, whereas one the thread makes once, such as a buffer the
    /// shared array pool gave back in a collection and must allocate again, appears in one run only, so the least of the
    /// runs counts what serializing allocates and nothing else. A run that allocates nothing ends the measurement.
    /// </remarks>
    private static long MeasureSerializeCalls<T>(ArrayBufferWriter<byte> output, T value, int calls)
    {
        long least = long.MaxValue;
        for (int attempt = 0; attempt < SerializeMeasureAttempts && least > 0; attempt++)
            least = Math.Min(least, MeasureSerializeRun(output, value, calls));

        return least;
    }

    /// <summary>
    /// Measures the bytes allocated by one run of serializing a value a number of times into a destination reset before
    /// each call, after warm-up calls.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="output">The destination.</param>
    /// <param name="value">The value.</param>
    /// <param name="calls">The number of measured calls.</param>
    /// <returns>The bytes allocated on the current thread by the measured calls.</returns>
    private static long MeasureSerializeRun<T>(ArrayBufferWriter<byte> output, T value, int calls)
    {
        for (int i = 0; i < 3; i++)
        {
            output.ResetWrittenCount();
            YamlSerializer.Serialize(output, value);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < calls; i++)
        {
            output.ResetWrittenCount();
            YamlSerializer.Serialize(output, value);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// Creates rows of objects whose members cover every kind of value a row is written with.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    /// <returns>The rows.</returns>
    private static List<AllocationRow> CreateRows(int count) =>
        Enumerable.Range(0, count).Select(i => new AllocationRow
        {
            Name = "row",
            Note = "a: b",
            Answer = i,
            Small = (short)-i,
            Large = long.MaxValue - i,
            Unsigned = (uint)i,
            Ratio = i + 0.25,
            Active = i % 2 == 0,
            Level = (AllocationLevel)(i % 3),
            Optional = i % 2 == 0 ? i : null,
            Tags = ["first", "true"],
            Counters = new Dictionary<string, int>(StringComparer.Ordinal) { ["views"] = i, ["orders"] = 2 },
            Child = new AllocationChild { Value = i },
        }).ToList();

    /// <summary>
    /// Builds a flat YAML mapping of <paramref name="count" /> integer-valued lines.
    /// </summary>
    /// <param name="count">The number of lines.</param>
    /// <returns>The YAML text.</returns>
    private static string BuildFlatDocument(int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
            sb.Append("key").Append(i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)).Append(": ").Append(i).Append('\n');

        return sb.ToString();
    }

    /// <summary>
    /// Builds a flat YAML mapping of <paramref name="count" /> double-quoted string lines, each carrying an escape.
    /// </summary>
    /// <param name="count">The number of lines.</param>
    /// <returns>The YAML text.</returns>
    private static string BuildQuotedDocument(int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
            sb.Append("key").Append(i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)).Append(": \"value\\t").Append(i).Append("\"\n");

        return sb.ToString();
    }

    /// <summary>
    /// Builds a YAML sequence of <paramref name="count" /> block mappings that repeat the same three keys, with integer
    /// and Boolean values, so that parsing it decodes no string but its keys.
    /// </summary>
    /// <param name="count">The number of mappings.</param>
    /// <returns>The UTF-8 YAML bytes.</returns>
    private static byte[] BuildItemsKeysDocument(int count)
    {
        var sb = new StringBuilder("items:\n");
        for (int i = 0; i < count; i++)
            sb.Append("  - Id: ").Append(i).Append("\n    Code: ").Append(i * 7).Append("\n    Flag: ").Append(i % 2 == 0 ? "true" : "false").Append('\n');

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Builds a YAML sequence of <paramref name="count" /> flow mappings of three integer-valued keys of five characters,
    /// the same three in every mapping or different in every mapping, so that both documents have the same length and
    /// the same rows.
    /// </summary>
    /// <param name="count">The number of mappings.</param>
    /// <param name="distinct">
    /// <see langword="true" /> to give every mapping keys of its own; <see langword="false" /> to repeat three keys.
    /// </param>
    /// <returns>The UTF-8 YAML bytes.</returns>
    private static byte[] BuildFlowKeysDocument(int count, bool distinct)
    {
        var sb = new StringBuilder("rows:\n");
        for (int i = 0; i < count; i++)
        {
            sb.Append("  - {");
            for (int k = 0; k < 3; k++)
            {
                string key = distinct
                    ? "k" + ((i * 3) + k).ToString("D4", System.Globalization.CultureInfo.InvariantCulture)
                    : "k" + new string((char)('a' + k), 4);
                sb.Append(k == 0 ? string.Empty : ", ").Append(key).Append(": ").Append(i % 10);
            }

            sb.Append("}\n");
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    /// <summary>
    /// Measures the managed bytes a parse of <paramref name="bytes" /> allocates beyond the row store it keeps, whose size
    /// a separate parse through <see cref="Utf8YamlReader" /> gives, and beyond its copy of the source.
    /// </summary>
    /// <param name="bytes">The UTF-8 YAML bytes.</param>
    /// <param name="parse">The parse to measure.</param>
    /// <returns>
    /// The bytes the parse allocates, less the rows' size and the source's; it differs between documents by what they
    /// allocate beyond those, since the arrays' own headers are the same for every document.
    /// </returns>
    private static long MeasureBeyondRowsAndSource(byte[] bytes, Action<byte[]> parse)
    {
        long rows = new Utf8YamlReader(bytes).Rows.Length;
        return Measure(() => parse(bytes)) - (rows * Unsafe.SizeOf<YamlReaderRow>()) - bytes.Length;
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
    /// The levels a row is written with, by name.
    /// </summary>
    private enum AllocationLevel
    {
        /// <summary>The low level.</summary>
        Low,

        /// <summary>The medium level.</summary>
        Medium,

        /// <summary>The high level.</summary>
        High,
    }

    /// <summary>
    /// A row holding every kind of value the per-value allocation test writes.
    /// </summary>
    private sealed class AllocationRow
    {
        /// <summary>Gets or sets a string written plain.</summary>
        /// <value>The name.</value>
        public string? Name { get; set; }

        /// <summary>Gets or sets a string written quoted.</summary>
        /// <value>The note.</value>
        public string? Note { get; set; }

        /// <summary>Gets or sets an integer whose key is written quoted.</summary>
        /// <value>The answer.</value>
        [PropertyName("yes")]
        public int Answer { get; set; }

        /// <summary>Gets or sets a 16-bit integer.</summary>
        /// <value>The small value.</value>
        public short Small { get; set; }

        /// <summary>Gets or sets a 64-bit integer.</summary>
        /// <value>The large value.</value>
        public long Large { get; set; }

        /// <summary>Gets or sets an unsigned 32-bit integer.</summary>
        /// <value>The unsigned value.</value>
        public uint Unsigned { get; set; }

        /// <summary>Gets or sets a floating-point number.</summary>
        /// <value>The ratio.</value>
        public double Ratio { get; set; }

        /// <summary>Gets or sets a Boolean.</summary>
        /// <value>Whether the row is active.</value>
        public bool Active { get; set; }

        /// <summary>Gets or sets an enumeration value.</summary>
        /// <value>The level.</value>
        public AllocationLevel Level { get; set; }

        /// <summary>Gets or sets a nullable integer.</summary>
        /// <value>The optional value.</value>
        public int? Optional { get; set; }

        /// <summary>Gets or sets a sequence of strings.</summary>
        /// <value>The tags.</value>
        public List<string>? Tags { get; set; }

        /// <summary>Gets or sets a mapping of counters.</summary>
        /// <value>The counters.</value>
        public Dictionary<string, int>? Counters { get; set; }

        /// <summary>Gets or sets a nested object.</summary>
        /// <value>The child.</value>
        public AllocationChild? Child { get; set; }
    }

    /// <summary>
    /// A nested object of a row.
    /// </summary>
    private sealed class AllocationChild
    {
        /// <summary>Gets or sets the value.</summary>
        /// <value>The value.</value>
        public int Value { get; set; }
    }
}
