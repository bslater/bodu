// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteInlineComment.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Contains the member tests for <see cref="Utf8TomlWriter.WriteInlineComment(string)" />.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Gets the documents with a comment in every place <see cref="Utf8TomlWriter.WriteInlineComment(string)" /> can put one, with
    /// their text.
    /// </summary>
    /// <value>One row per place.</value>
    public static IEnumerable<object[]> InlineCommentRows
    {
        get
        {
            yield return [new LayoutKat("after a value", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("a", 1);
                w.WriteInlineComment(" one");
                w.WriteString("b", "#");
                w.WriteInlineComment(" two");
                w.WriteEndTable();
            }, "a = 1 # one\nb = \"#\" # two\n")];
            yield return [new LayoutKat("after an array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteEndArray();
                w.WriteInlineComment(" a");
                w.WriteStartArray("b");
                w.WriteEndArray();
                w.WriteInlineComment(" b");
                w.WriteEndTable();
            }, "a = [1] # a\nb = [] # b\n")];
            yield return [new LayoutKat("after a table header", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteInlineComment(" s");
                w.WriteInteger("k", 1);
                w.WriteStartTable("t");
                w.WriteInlineComment(" t");
                w.WriteEndTable();
                w.WriteEndTable();
                w.WriteEndTable();
            }, "[s] # s\nk = 1\n\n[s.t] # t\n")];
            yield return [new LayoutKat("after a value written after a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteEndTable();
                w.WriteInteger("a", 1);
                w.WriteInlineComment(" a");
                w.WriteEndTable();
            }, "a = 1 # a\n\n[s]\n")];
            yield return [new LayoutKat("after an array written after a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteEndTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteEndArray();
                w.WriteInlineComment(" a");
                w.WriteEndTable();
            }, "a = [1] # a\n\n[s]\n")];
            yield return [new LayoutKat("after the headers of an array of tables", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartTable();
                w.WriteInlineComment(" first");
                w.WriteInteger("k", 1);
                w.WriteInlineComment(" k");
                w.WriteEndTable();
                w.WriteStartTable();
                w.WriteInlineComment(" second");
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "[[a]] # first\nk = 1 # k\n\n[[a]] # second\n")];
            yield return [new LayoutKat("after the headers of an array of tables, hinted", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("a");
                w.WriteStartArrayOfTables();
                w.WriteStartTable();
                w.WriteInlineComment(" first");
                w.WriteInteger("k", 1);
                w.WriteInlineComment(" k");
                w.WriteEndTable();
                w.WriteStartTable();
                w.WriteInlineComment(" second");
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "[[a]] # first\nk = 1 # k\n\n[[a]] # second\n")];
            yield return [new LayoutKat("after an array element", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteInlineComment(" one");
                w.WriteInteger(2);
                w.WriteStartArray();
                w.WriteInteger(3);
                w.WriteInlineComment(" three");
                w.WriteEndArray();
                w.WriteInlineComment(" array");
                w.WriteEndArray();
                w.WriteInlineComment(" a");
                w.WriteEndTable();
            }, "a = [\n    1, # one\n    2,\n    [\n        3, # three\n    ], # array\n] # a\n")];
            yield return [new LayoutKat("after the start of a table written inline", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteInlineComment(" t");
                w.WriteInteger("k", 2);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    1,\n    { k = 2 }, # t\n]\n")];
            yield return [new LayoutKat("after a value in a table written inline", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteInteger("k", 2);
                w.WriteInlineComment(" k");
                w.WriteInteger("l", 3);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    1,\n    # k\n    { k = 2, l = 3 },\n]\n")];
            yield return [new LayoutKat("after the start of the root table", (ref Utf8TomlWriter w) =>
            {
                w.WriteComment(" top");
                w.WriteStartTable();
                w.WriteInlineComment(" root");
                w.WriteInteger("a", 1);
                w.WriteEndTable();
            }, "# top\n# root\n\na = 1\n")];
            yield return [new LayoutKat("after the start of a root table with no comment above it", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInlineComment(" root");
                w.WriteStartTable("s");
                w.WriteEndTable();
                w.WriteInteger("a", 1);
                w.WriteEndTable();
            }, "# root\n\na = 1\n\n[s]\n")];
            yield return [new LayoutKat("with a comment above the same value", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" above");
                w.WriteInteger("a", 1);
                w.WriteInlineComment(" after");
                w.WriteComment(" next");
                w.WriteInteger("b", 2);
                w.WriteEndTable();
            }, "# above\na = 1 # after\n# next\nb = 2\n")];
        }
    }

    /// <summary>
    /// Gets the documents that end by writing an inline comment where no line can take one.
    /// </summary>
    /// <value>One row per place.</value>
    public static IEnumerable<object[]> MisplacedInlineCommentRows
    {
        get
        {
            yield return [new LayoutKat("before the root table", (ref Utf8TomlWriter w) =>
            {
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after a table has ended", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteEndTable();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after a table has ended, with a key written after an earlier one", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteEndTable();
                w.WriteInteger("a", 1);
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after an array of tables has ended", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after an array of tables has ended, hinted", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("a");
                w.WriteStartArrayOfTables();
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after an array of tables in an array has ended", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartArray();
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after a table in an array has ended", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after a comment", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("a", 1);
                w.WriteComment(" c");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after a comment in an array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteComment(" c");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after another inline comment", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("a", 1);
                w.WriteInlineComment(" c");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after another inline comment on the root table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInlineComment(" c");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after another inline comment in an array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteInlineComment(" c");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after a key", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("a", 1);
                w.WritePropertyName("b");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after a key in a table written inline", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteInteger("k", 1);
                w.WritePropertyName("b");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after the start of an array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after the start of an array, hinted", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("a");
                w.WriteStartArrayOfTables();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after the start of an array in an array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartArray();
                w.WriteInlineComment(" x");
            }, string.Empty)];
            yield return [new LayoutKat("after the document", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteInlineComment(" x");
            }, string.Empty)];
        }
    }

    /// <summary>
    /// Verifies that an inline comment is written at the end of the line of what was written last, by a writer that
    /// buffers its document and by one that renders it.
    /// </summary>
    /// <param name="kat">The document and its text.</param>
    [TestMethod]
    [DynamicData(nameof(InlineCommentRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteInlineComment_WhenALineCanTakeIt_ShouldEndTheLineWithIt(LayoutKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        Assert.AreEqual(kat.Expected, WriteDocument((ref Utf8TomlWriter w) => kat.Build(ref w)), "The buffered writer wrote another document.");
        Assert.AreEqual(kat.Expected, WriteRenderedDocument(kat.Build), "The rendering writer wrote another document.");
    }

    /// <summary>
    /// Verifies that an inline comment where no line can take one is rejected, by a writer that buffers its document and
    /// by one that renders it.
    /// </summary>
    /// <param name="kat">The document.</param>
    [TestMethod]
    [DynamicData(nameof(MisplacedInlineCommentRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteInlineComment_WhenNoLineCanTakeIt_ShouldThrowInvalidOperationException(LayoutKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => { _ = WriteDocument((ref Utf8TomlWriter w) => kat.Build(ref w)); });
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => { _ = WriteRenderedDocument(kat.Build); });
    }

    /// <summary>
    /// Verifies that text that cannot end a line as a comment is rejected.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("a\nb", DisplayName = "line feed")]
    [DataRow("a\r\nb", DisplayName = "carriage return and line feed")]
    [DataRow("a\u0001b", DisplayName = "control character")]
    [DataRow("a\u007fb", DisplayName = "delete")]
    public void WriteInlineComment_WhenTextCannotEndALine_ShouldThrowArgumentException(string text)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            writer.WriteStartTable();
            writer.WriteInteger("a", 1);
            writer.WriteInlineComment(text);
        });

        Assert.AreEqual("text", exception.ParamName);
    }

    /// <summary>
    /// Verifies that text with an unpaired surrogate, which has no UTF-8 encoding, is rejected.
    /// </summary>
    /// <param name="surrogate">The code unit of the surrogate.</param>
    [TestMethod]
    [DataRow(0xD800, DisplayName = "high surrogate")]
    [DataRow(0xDC00, DisplayName = "low surrogate")]
    public void WriteInlineComment_WhenTextHasUnpairedSurrogate_ShouldThrowArgumentException(int surrogate)
    {
        // An attribute argument is stored as UTF-8, which would replace the surrogate, so the text is built here.
        string text = "a" + (char)surrogate + "b";

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            writer.WriteStartTable();
            writer.WriteInteger("a", 1);
            writer.WriteInlineComment(text);
        });

        Assert.AreEqual("text", exception.ParamName);
    }

    /// <summary>
    /// Verifies that a <see langword="null" /> inline comment is rejected.
    /// </summary>
    [TestMethod]
    public void WriteInlineComment_WhenTextIsNull_ShouldThrowArgumentNullException()
    {
        ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            writer.WriteInlineComment(null!);
        });

        Assert.AreEqual("text", exception.ParamName);
    }
}
