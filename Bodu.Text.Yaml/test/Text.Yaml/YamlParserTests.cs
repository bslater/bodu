// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParserTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies how the parser reads documents in the simple block form, which it reads in one pass, by holding the rows it
/// produces to the rows the general parse produces for the same document, and the positions the rows record to those
/// the general parse records. Test methods live in the member-specific partial files (for example
/// <c>YamlParserTests.TryParseSimpleBlockDocument.cs</c>).
/// </summary>
[TestClass]
public partial class YamlParserTests
{
    /// <summary>The reader option sets every cross-check reads under: both schemas, every duplicate-key and merge-key policy, and small maximum depths.</summary>
    internal static readonly YamlReaderOptions[] CrossCheckOptions =
    [
        default,
        new YamlReaderOptions { SpecVersion = YamlSpecVersion.V1_1 },
        new YamlReaderOptions { DuplicateKeyBehavior = YamlDuplicateKeyBehavior.UseFirst },
        new YamlReaderOptions { SpecVersion = YamlSpecVersion.V1_1, DuplicateKeyBehavior = YamlDuplicateKeyBehavior.UseLast, MergeKeyBehavior = YamlMergeKeyBehavior.PreserveAsNormalKey },
        new YamlReaderOptions { MaxDepth = 3, MergeKeyBehavior = YamlMergeKeyBehavior.Disabled },
        new YamlReaderOptions { MaxDepth = 1 },
    ];

    /// <summary>
    /// Reads a document both in one pass, when it is in the simple block form, and by the general parse, and asserts
    /// that a document the one-pass reading reads is read by the general parse without error into the same store, and
    /// that a document it declines leaves the store empty.
    /// </summary>
    /// <param name="source">The document's UTF-8 source.</param>
    /// <param name="options">The reader options.</param>
    /// <param name="label">The label that names the document in a failure.</param>
    /// <returns><see langword="true" /> when the one-pass reading read the document.</returns>
    internal static bool AssertReadsAsGeneralParse(byte[] source, YamlReaderOptions options, string label)
    {
        YamlReaderStore simple = CreateStore(source);
        bool read = YamlParser.TryParseSimpleBlockDocument(
            simple, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);
        if (!read)
        {
            Assert.AreEqual(0, simple.RowCount, $"{label}: the declined document left rows in the store.");
            return false;
        }

        YamlReaderStore general = CreateStore(source);
        try
        {
            YamlParser.ParseGeneralDocument(
                general, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);
        }
        catch (YamlFormatException exception)
        {
            Assert.Fail($"{label}: the one-pass reading read a document the general parse rejects: {exception.Message}");
        }

        AssertStoresEqual(general, simple, label);
        return true;
    }

    /// <summary>
    /// Reads a document under every cross-check option set, asserting what <see cref="AssertReadsAsGeneralParse" />
    /// asserts.
    /// </summary>
    /// <param name="document">The document's text.</param>
    /// <param name="label">The label that names the document in a failure.</param>
    /// <returns>The number of option sets under which the one-pass reading read the document.</returns>
    internal static int AssertReadsAsGeneralParseUnderEveryOption(string document, string label) =>
        AssertReadsAsGeneralParseUnderEveryOption(Encoding.UTF8.GetBytes(document), label);

    /// <summary>
    /// Reads a document's bytes under every cross-check option set, asserting what
    /// <see cref="AssertReadsAsGeneralParse" /> asserts.
    /// </summary>
    /// <param name="source">The document's UTF-8 source, which need not be valid UTF-8.</param>
    /// <param name="label">The label that names the document in a failure.</param>
    /// <returns>The number of option sets under which the one-pass reading read the document.</returns>
    internal static int AssertReadsAsGeneralParseUnderEveryOption(byte[] source, string label)
    {
        int read = 0;
        for (int i = 0; i < CrossCheckOptions.Length; i++)
        {
            if (AssertReadsAsGeneralParse(source, CrossCheckOptions[i], string.Create(CultureInfo.InvariantCulture, $"{label} [options {i}]")))
                read++;
        }

        return read;
    }

    /// <summary>
    /// Creates an unpooled store over a copy of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The store.</returns>
    internal static YamlReaderStore CreateStore(byte[] source)
    {
        var store = new YamlReaderStore(pooled: false);
        store.SetSource((byte[])source.Clone(), source.Length);
        return store;
    }

    /// <summary>
    /// Asserts that two stores hold the same rows, decoded text, names and node properties.
    /// </summary>
    /// <param name="expected">The store the general parse produced.</param>
    /// <param name="actual">The store the one-pass reading produced.</param>
    /// <param name="label">The label that names the document in a failure.</param>
    internal static void AssertStoresEqual(YamlReaderStore expected, YamlReaderStore actual, string label)
    {
        Assert.AreEqual(expected.RowCount, actual.RowCount, $"{label}: row count");
        Assert.AreEqual(expected.TextLength, actual.TextLength, $"{label}: decoded text length");
        Assert.IsTrue(
            expected.TextBuffer.AsSpan(0, expected.TextLength).SequenceEqual(actual.TextBuffer.AsSpan(0, actual.TextLength)),
            $"{label}: decoded text");
        Assert.AreEqual(expected.NameCount, actual.NameCount, $"{label}: name count");
        Assert.AreEqual(expected.PropertyCount, actual.PropertyCount, $"{label}: node property count");

        ReadOnlySpan<YamlReaderRow> expectedRows = expected.Rows.AsSpan(0, expected.RowCount);
        ReadOnlySpan<YamlReaderRow> actualRows = actual.Rows.AsSpan(0, actual.RowCount);
        for (int i = 0; i < expectedRows.Length; i++)
        {
            ReadOnlySpan<byte> expectedBytes = MemoryMarshal.AsBytes(expectedRows.Slice(i, 1));
            ReadOnlySpan<byte> actualBytes = MemoryMarshal.AsBytes(actualRows.Slice(i, 1));
            if (!expectedBytes.SequenceEqual(actualBytes))
                Assert.Fail($"{label}: row {i} differs; expected {Describe(expectedRows[i])}, actual {Describe(actualRows[i])}");
        }
    }

    /// <summary>
    /// Describes every field of a row.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>The description.</returns>
    internal static string Describe(YamlReaderRow row) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"[Kind={row.Kind} Flags={row.Flags} ValueKind={row.ValueKind} Style={row.ScalarStyle} Bits=0x{row.ScalarBits:X16} Offset={row.Offset} SourceLength={row.SourceLength} FirstChild={row.FirstChild} NextSibling={row.NextSibling} KeyStart={row.KeyStart} KeyLength={row.KeyLength} Properties={row.Properties}]");

    /// <summary>
    /// A mapping of two integer members, to which a node that is not an integer cannot bind.
    /// </summary>
    private sealed class PositionPair
    {
        /// <summary>
        /// Gets or sets the first member.
        /// </summary>
        /// <value>The first member's value.</value>
        public int A { get; set; }

        /// <summary>
        /// Gets or sets the second member.
        /// </summary>
        /// <value>The second member's value.</value>
        public int B { get; set; }
    }

    /// <summary>
    /// A mapping of a nested mapping and a sequence of integers.
    /// </summary>
    private sealed class PositionOuter
    {
        /// <summary>
        /// Gets or sets the nested mapping.
        /// </summary>
        /// <value>The nested mapping, or <see langword="null" />.</value>
        public PositionPair? X { get; set; }

        /// <summary>
        /// Gets or sets the sequence of integers.
        /// </summary>
        /// <value>The sequence, or <see langword="null" />.</value>
        public List<int>? Items { get; set; }
    }
}
