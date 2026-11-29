// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlAllocationTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;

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
    /// Verifies that parsing flow mappings that repeat their keys allocates less than parsing the same mappings with keys
    /// of the same length that differ in every mapping, by at least the strings of all the repeated keys, so each flow
    /// mapping key is decoded once per parse.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void YamlDocument_WhenParsingRepeatedFlowMappingKeys_ShouldDecodeEachKeyOnce()
    {
        const int Mappings = 300;
        byte[] repeated = BuildFlowKeysDocument(Mappings, distinct: false);
        byte[] distinct = BuildFlowKeysDocument(Mappings, distinct: true);

        long repeatedBytes = Measure(() =>
        {
            using var document = YamlDocument.Parse(repeated);
        });
        long distinctBytes = Measure(() =>
        {
            using var document = YamlDocument.Parse(distinct);
        });

        // Every key is five characters, a string of 32 bytes, and the repeated document decodes its three keys once, so
        // it saves all but three of the distinct document's key strings; nine tenths of them leave room for noise.
        long repeatedKeyStrings = ((3L * Mappings) - 3) * 32;
        Assert.AreEqual(distinct.Length, repeated.Length);
        Assert.IsGreaterThan(repeatedKeyStrings * 9 / 10, distinctBytes - repeatedBytes, $"Repeating the flow mapping keys saved {distinctBytes - repeatedBytes} bytes; decoding each once saves {repeatedKeyStrings}.");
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
}
