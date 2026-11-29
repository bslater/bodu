// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilderTests.KeyIndex.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the hashed key index through which the builder finds the keys of a table that has grown past 32 children,
/// and which a document inherits for its lookups: on either side of the threshold every key is found, a repeated key
/// is rejected where it starts, and a key spelled with escapes is the same key as its plain spelling.
/// </summary>
public sealed partial class TomlDocumentBuilderTests
{
    /// <summary>
    /// The child count at which a table is indexed, which these tests cross from either side.
    /// </summary>
    private const int IndexThreshold = 32;

    /// <summary>
    /// Verifies that a table with a child count either side of the index threshold, and well past it, holds every key in
    /// order and finds every key by name, while a name it does not hold, or holds in another case, is not found.
    /// </summary>
    /// <param name="count">The number of keys in the table.</param>
    [TestMethod]
    [DataRow(IndexThreshold - 1)]
    [DataRow(IndexThreshold)]
    [DataRow(IndexThreshold + 1)]
    [DataRow(2_000)]
    public void Parse_WhenTableIsEitherSideOfTheIndexThreshold_ShouldFindEveryKey(int count)
    {
        using var document = TomlDocument.Parse(FlatTable(count));
        TomlElement table = document.RootElement.GetProperty("t");

        string[] names = Keys(table);
        Assert.HasCount(count, names);
        for (int i = 0; i < count; i++)
        {
            Assert.AreEqual(KeyName(i), names[i]);
            Assert.AreEqual((long)i, table.GetProperty(KeyName(i)).GetInt64());
            Assert.IsFalse(table.TryGetProperty(KeyName(i).ToUpperInvariant(), out _));
        }

        Assert.IsFalse(table.TryGetProperty("missing", out _));
        Assert.IsFalse(table.TryGetProperty(string.Empty, out _));
    }

    /// <summary>
    /// Verifies that a table either side of the index threshold that repeats one of its keys, bare or with escapes, is
    /// rejected as a duplicate key where the repeated key starts.
    /// </summary>
    /// <param name="count">The number of keys before the repeated one.</param>
    /// <param name="escaped">Whether the repeated key is spelled with escapes.</param>
    [TestMethod]
    [DataRow(IndexThreshold - 1, false)]
    [DataRow(IndexThreshold, false)]
    [DataRow(IndexThreshold + 1, false)]
    [DataRow(IndexThreshold - 1, true)]
    [DataRow(IndexThreshold + 1, true)]
    public void Parse_WhenTableEitherSideOfTheIndexThresholdRepeatsAKey_ShouldThrowAtTheRepeatedKey(int count, bool escaped)
    {
        string repeated = escaped ? "\"\\u006b0000\"" : KeyName(0);
        string toml = FlatTable(count) + repeated + " = 1\n";

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlDocument.Parse(toml);
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlDuplicateKey, ex.Message);
        Assert.AreEqual(count + 2, ex.LineNumber);
        Assert.AreEqual(1, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that keys spelled with escapes in a table past the index threshold are found by their decoded text,
    /// and that a later header or dotted key spelling one of them plainly reaches the same table.
    /// </summary>
    [TestMethod]
    public void Parse_WhenIndexedTableHoldsEscapedKeys_ShouldMatchTheirPlainSpelling()
    {
        var toml = new StringBuilder("[t]\n");
        for (int i = 0; i < IndexThreshold + 8; i++)
            toml.Append("\"e\\u00e9").Append(i.ToString(CultureInfo.InvariantCulture)).Append("\" = { v = ").Append(i).Append(" }\n");

        toml.Append("\"e\u00e95\".w = 7\n");

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlDocument.Parse(toml.ToString());
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlExtendInlineTable, ex.Message);

        string valid = toml.ToString().Replace("\"e\u00e95\".w = 7\n", "'e\u00e9x' = 1\n", StringComparison.Ordinal);
        using var document = TomlDocument.Parse(valid);
        TomlElement table = document.RootElement.GetProperty("t");
        Assert.AreEqual(5L, table.GetProperty("e\u00e95").GetProperty("v").GetInt64());
        Assert.AreEqual(1L, table.GetProperty("e\u00e9x").GetInt64());
        Assert.AreEqual(IndexThreshold + 9, table.EnumerateObject().Count());
    }

    /// <summary>
    /// Verifies that a lookup in an indexed table by a name that is not well-formed UTF-16, holding an unpaired
    /// surrogate, finds nothing, as it does in a table below the threshold, rather than matching the replacement
    /// character a lenient encoding would substitute.
    /// </summary>
    /// <param name="count">The number of keys in the table, besides the key of the replacement character.</param>
    [TestMethod]
    [DataRow(IndexThreshold - 2)]
    [DataRow(IndexThreshold + 1)]
    public void Parse_WhenNameHoldsAnUnpairedSurrogate_ShouldNotFindTheReplacementCharacterKey(int count)
    {
        using var document = TomlDocument.Parse(FlatTable(count) + "\"\uFFFD\" = 1\n");
        TomlElement table = document.RootElement.GetProperty("t");

        Assert.IsTrue(table.TryGetProperty("\uFFFD", out _));
        Assert.IsFalse(table.TryGetProperty("\uD800", out _));
        Assert.IsFalse(table.TryGetProperty("\uDFFF", out _));
    }

    /// <summary>
    /// Verifies that a lookup in an indexed table by a name either side of the length an indexed lookup encodes on the
    /// stack, 256 code units, finds the key of that length and only it.
    /// </summary>
    /// <param name="length">The length of the long key, in code units.</param>
    [TestMethod]
    [DataRow(256)]
    [DataRow(257)]
    public void Parse_WhenIndexedLookupNameIsEitherSideOfTheStackLength_ShouldFindTheKey(int length)
    {
        string name = new('\u00e9', length);
        using var document = TomlDocument.Parse(FlatTable(IndexThreshold + 1) + "\"" + name + "\" = 1\n");
        TomlElement table = document.RootElement.GetProperty("t");

        Assert.AreEqual(1L, table.GetProperty(name).GetInt64());
        Assert.IsFalse(table.TryGetProperty(name + "\u00e9", out _));
        Assert.IsFalse(table.TryGetProperty(name[..^1], out _));
    }

    /// <summary>
    /// Verifies that a lookup in an indexed table by a name longer than an indexed lookup encodes, one mebibyte of code
    /// units, compares it with each key's text instead, and so still finds the key of that length.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenIndexedLookupNameIsLongerThanTheIndexEncodes_ShouldFindTheKey()
    {
        string name = new('k', (1 << 20) + 1);
        using var document = TomlDocument.Parse(FlatTable(IndexThreshold + 1) + name + " = 1\n");
        TomlElement table = document.RootElement.GetProperty("t");

        Assert.AreEqual(1L, table.GetProperty(name).GetInt64());
        Assert.IsFalse(table.TryGetProperty(name + "k", out _));
    }

    /// <summary>
    /// Builds a document holding a table <c>t</c> of <paramref name="count" /> integer keys.
    /// </summary>
    /// <param name="count">The number of keys.</param>
    /// <returns>The TOML text, each key on its own line after the header.</returns>
    private static string FlatTable(int count)
    {
        var toml = new StringBuilder("[t]\n");
        for (int i = 0; i < count; i++)
            toml.Append(KeyName(i)).Append(" = ").Append(i).Append('\n');

        return toml.ToString();
    }

    /// <summary>
    /// Returns the name of the key at a position of the table <see cref="FlatTable" /> builds.
    /// </summary>
    /// <param name="index">The key's position.</param>
    /// <returns>The key, <c>k</c> and the position in four digits.</returns>
    private static string KeyName(int index) =>
        "k" + index.ToString("D4", CultureInfo.InvariantCulture);
}
