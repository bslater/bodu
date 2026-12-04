// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilderTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the behavior of <see cref="TomlDocumentBuilder" />, the structural TOML parser, with particular focus on
/// the lexical/structural validation split: every rule enforced by the builder's flag-and-link row store must be
/// rejected by the builder even though the same input lexes cleanly.
/// </summary>
[TestClass]
public sealed partial class TomlDocumentBuilderTests
{
    /// <summary>
    /// Verifies that a structurally invalid document lexes cleanly but is rejected by the builder, proving the
    /// validation split.
    /// </summary>
    /// <param name="toml">The structurally invalid TOML source.</param>
    [TestMethod]
    [DataRow("a = 1\na = 2\n", DisplayName = "duplicate key")]
    [DataRow("a.b = 1\na.b = 2\n", DisplayName = "duplicate dotted key")]
    [DataRow("[a]\n[a]\n", DisplayName = "duplicate table header")]
    [DataRow("a.b = 1\n[a.b]\n", DisplayName = "header reopening dotted table")]
    [DataRow("[a]\nb = 1\n[a.b]\n", DisplayName = "header on value key")]
    [DataRow("a = 1\n[a]\n", DisplayName = "table header on scalar key")]
    [DataRow("a = {x = 1}\n[a]\n", DisplayName = "header reopening inline table")]
    [DataRow("a = {x = 1}\na.y = 2\n", DisplayName = "dotted key extending inline table")]
    [DataRow("a = {x = 1}\n[a.b]\n", DisplayName = "header extending inline table")]
    [DataRow("a = [1]\n[[a]]\n", DisplayName = "array-table appending to static array")]
    [DataRow("a = 1\n[[a]]\n", DisplayName = "array-table on scalar key")]
    [DataRow("a.b = 1\na.b.c = 2\n", DisplayName = "dotted key through scalar")]
    public void Parse_WhenStructurallyInvalid_ShouldLexCleanlyAndFailInBuilder(string toml)
    {
        byte[] source = Encoding.UTF8.GetBytes(toml);

        // The lexer accepts the document: the rule under test is structural, not lexical.
        var lexer = new Utf8TomlReader(source, new TomlReaderOptions { SpecVersion = TomlSpecVersion.V1_0 });
        while (lexer.Read())
        {
        }

        // The builder rejects it, carrying a position from the offending token.
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentBuilder(TomlSpecVersion.V1_0, 256).Parse(source);
        });

        Assert.IsNotNull(ex.LineNumber);
        Assert.IsNotNull(ex.ColumnNumber);
        Assert.IsNotNull(ex.Offset);
    }

    /// <summary>
    /// Verifies that out-of-line headers merge their members into nested position, preserving insertion order.
    /// </summary>
    [TestMethod]
    public void Parse_WhenOutOfLineHeaders_ShouldMergeIntoNestedTables()
    {
        using var document = TomlDocument.Parse("[server]\nhost = \"a\"\n\n[client]\ntimeout = 5\n\n[server.tls]\nenabled = true\n");
        TomlElement root = document.RootElement;

        CollectionAssert.AreEqual(new[] { "server", "client" }, Keys(root));

        TomlElement server = root.GetProperty("server");
        CollectionAssert.AreEqual(new[] { "host", "tls" }, Keys(server));
        Assert.AreEqual("a", server.GetProperty("host").GetString());
        Assert.IsTrue(server.GetProperty("tls").GetProperty("enabled").GetBoolean());
    }

    /// <summary>
    /// Verifies that an array-of-tables materializes as an array whose elements are tables, appending across headers.
    /// </summary>
    [TestMethod]
    public void Parse_WhenArrayOfTables_ShouldAppendElements()
    {
        using var document = TomlDocument.Parse("[[p]]\nn = 1\n\n[[p]]\nn = 2\n");
        TomlElement p = document.RootElement.GetProperty("p");

        Assert.AreEqual(TomlValueKind.Array, p.ValueKind);
        Assert.AreEqual(2, p.GetArrayLength());
        Assert.AreEqual(1L, p[0].GetProperty("n").GetInt64());
        Assert.AreEqual(2L, p[1].GetProperty("n").GetInt64());
    }

    /// <summary>
    /// Verifies that nesting beyond the configured maximum depth is rejected by the builder.
    /// </summary>
    [TestMethod]
    public void Parse_WhenNestingExceedsMaxDepth_ShouldThrowTomlFormatException()
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentBuilder(TomlSpecVersion.V1_0, 3).Parse(Encoding.UTF8.GetBytes("a = [[[[1]]]]\n"));
        });

        Assert.IsTrue(ex.Message.Contains("3", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that nesting at exactly the configured maximum depth is accepted.
    /// </summary>
    [TestMethod]
    public void Parse_WhenNestingAtMaxDepth_ShouldSucceed()
    {
        using var document = TomlDocument.Parse("a = [[[1]]]\n", new TomlDocumentOptions { MaxDepth = 3 });

        Assert.AreEqual(TomlValueKind.Table, document.RootElement.ValueKind);
        Assert.IsTrue(document.RootElement.TryGetProperty("a", out _));
    }

    /// <summary>
    /// Verifies that nesting beyond the absolute depth ceiling is rejected even when the configured maximum depth is far
    /// larger, so an unbounded configured depth cannot drive the parser into a <see cref="StackOverflowException" />.
    /// </summary>
    [TestMethod]
    public void Parse_WhenNestingExceedsAbsoluteCapDespiteLargeMaxDepth_ShouldThrowTomlFormatException()
    {
        int depth = TomlLimits.AbsoluteMaxDepth + 1;
        string toml = "a = " + new string('[', depth) + "1" + new string(']', depth) + "\n";

        _ = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentBuilder(TomlSpecVersion.V1_0, int.MaxValue).Parse(Encoding.UTF8.GetBytes(toml));
        });
    }

    /// <summary>
    /// Verifies that nesting at exactly the absolute depth ceiling is accepted, confirming the cap bounds rather than
    /// lowers the limit.
    /// </summary>
    [TestMethod]
    public void Parse_WhenNestingAtAbsoluteCap_ShouldSucceed()
    {
        int depth = TomlLimits.AbsoluteMaxDepth;
        string toml = "a = " + new string('[', depth) + "1" + new string(']', depth) + "\n";

        using var document = TomlDocument.Parse(toml, new TomlDocumentOptions { MaxDepth = int.MaxValue });

        Assert.AreEqual(TomlValueKind.Table, document.RootElement.ValueKind);
        Assert.IsTrue(document.RootElement.TryGetProperty("a", out _));
    }

    /// <summary>
    /// Verifies that the tables of an array of tables that spell the same keys differently, bare, quoted, literal and
    /// escaped, name their values by the keys' text in every table.
    /// </summary>
    [TestMethod]
    public void Parse_WhenTablesRepeatKeysInEverySpelling_ShouldNameEachValueByTheKeyText()
    {
        using var document = TomlDocument.Parse(
            "[[t]]\nname = 1\n\"quoted key\" = 2\n'lit' = 3\n\"\\u00e9\" = 4\n\"\" = 5\n\n"
            + "[[t]]\n\"name\" = 6\n'quoted key' = 7\nlit = 8\n\"\u00e9\" = 9\n'' = 10\n\n"
            + "[[t]]\n'name' = 11\n\"quoted\\u0020key\" = 12\n\"lit\" = 13\n'\u00e9' = 14\n\"\" = 15\n");
        TomlElement tables = document.RootElement.GetProperty("t");

        for (int i = 0; i < 3; i++)
        {
            CollectionAssert.AreEqual(new[] { "name", "quoted key", "lit", "\u00e9", string.Empty }, Keys(tables[i]));
            Assert.AreEqual((i * 5) + 1L, tables[i].GetProperty("name").GetInt64());
            Assert.AreEqual((i * 5) + 4L, tables[i].GetProperty("\u00e9").GetInt64());
        }
    }

    /// <summary>
    /// Verifies that a table that repeats a key the earlier tables also use, spelled another way, is rejected as a
    /// duplicate key where the repeated key starts.
    /// </summary>
    /// <param name="spelling">The second spelling of the key <c>name</c>.</param>
    [TestMethod]
    [DataRow("name", DisplayName = "bare")]
    [DataRow("\"name\"", DisplayName = "basic")]
    [DataRow("'name'", DisplayName = "literal")]
    [DataRow("\"\\u006eame\"", DisplayName = "escaped")]
    public void Parse_WhenTableRepeatsAKeyInAnotherSpelling_ShouldThrowTomlFormatException(string spelling)
    {
        string toml = string.Concat(Enumerable.Repeat("[[t]]\nname = 1\n", 3)) + "[[t]]\nname = 1\n" + spelling + " = 2\n";

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentBuilder(TomlSpecVersion.V1_0, 256).Parse(Encoding.UTF8.GetBytes(toml));
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlDuplicateKey, ex.Message);
        Assert.AreEqual(9, ex.LineNumber);
        Assert.AreEqual(1, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that a document with more distinct keys than the parse's key cache holds, followed by tables that repeat
    /// some of them, names every value by its own key.
    /// </summary>
    [TestMethod]
    public void Parse_WhenKeysOutnumberTheKeyCache_ShouldNameEveryValueByItsKey()
    {
        int count = (2 * KeyStringCache.MaxEntries) + 1;
        var toml = new StringBuilder("[wide]\n");
        for (int i = 0; i < count; i++)
            toml.Append('k').Append(i).Append(" = ").Append(i).Append('\n');

        for (int i = 0; i < 3; i++)
            toml.Append("[[rows]]\nk0 = 0\nk").Append(count - 1).Append(" = 1\n");

        using var document = TomlDocument.Parse(toml.ToString());
        TomlElement wide = document.RootElement.GetProperty("wide");
        TomlElement rows = document.RootElement.GetProperty("rows");

        string[] names = Keys(wide);
        Assert.HasCount(count, names);
        for (int i = 0; i < count; i++)
            Assert.AreEqual("k" + i, names[i]);

        CollectionAssert.AreEqual(new[] { "k0", "k" + (count - 1) }, Keys(rows[2]));
    }

    /// <summary>
    /// Verifies that the row store carries byte offsets into the UTF-8 source for each scalar.
    /// </summary>
    [TestMethod]
    public void Parse_WhenMultiByteContent_ShouldCarryByteOffsets()
    {
        // Bytes: s(0) sp(1) =(2) sp(3) "(4) é(5,6) "(7) LF(8) i(9) sp(10) =(11) sp(12) 1(13) LF(14).
        TomlReaderRow[] rows = new TomlDocumentBuilder(TomlSpecVersion.V1_0, 256).Parse(Encoding.UTF8.GetBytes("s = \"é\"\ni = 1\n"));

        TomlReaderRow first = rows[rows[0].FirstChild];
        TomlReaderRow second = rows[first.NextSibling];

        Assert.AreEqual(4, first.Offset);
        Assert.AreEqual(13, second.Offset);
    }

    /// <summary>
    /// Collects the property names of a table element in stored order.
    /// </summary>
    /// <param name="table">The table element to read.</param>
    /// <returns>The property names in order.</returns>
    private static string[] Keys(TomlElement table)
    {
        var names = new List<string>();
        foreach (TomlProperty property in table.EnumerateObject())
            names.Add(property.Name);

        return [.. names];
    }
}
