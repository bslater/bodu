// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteComment.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Contains the member tests for <see cref="Utf8TomlWriter.WriteComment(string)" />.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Gets the documents with a comment in every place <see cref="Utf8TomlWriter.WriteComment(string)" /> can put one, with
    /// their text.
    /// </summary>
    /// <value>One row per place.</value>
    public static IEnumerable<object[]> CommentRows
    {
        get
        {
            yield return [new LayoutKat("above a key, before and after the key is given", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" one");
                w.WriteInteger("a", 1);
                w.WritePropertyName("b");
                w.WriteComment(" two");
                w.WriteInteger(2);
                w.WriteEndTable();
            }, "# one\na = 1\n# two\nb = 2\n")];
            yield return [new LayoutKat("above a table header and a key under it", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("x", 1);
                w.WriteComment(" s");
                w.WriteStartTable("s");
                w.WriteComment(" k");
                w.WriteInteger("k", 2);
                w.WriteComment(" t");
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteEndTable();
                w.WriteEndTable();
            }, "x = 1\n\n# s\n[s]\n# k\nk = 2\n\n# t\n[s.t]\n")];
            yield return [new LayoutKat("above a key written after a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("a");
                w.WriteEndTable();
                w.WriteComment(" b");
                w.WriteStartTable("b");
                w.WriteEndTable();
                w.WriteComment(" c");
                w.WriteInteger("c", 1);
                w.WriteEndTable();
            }, "# c\nc = 1\n\n[a]\n\n# b\n[b]\n")];
            yield return [new LayoutKat("above late keys at two levels", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("a");
                w.WriteStartTable("b");
                w.WriteEndTable();
                w.WriteComment(" late");
                w.WriteInteger("late", 2);
                w.WriteEndTable();
                w.WriteComment(" root");
                w.WriteInteger("root", 1);
                w.WriteEndTable();
            }, "# root\nroot = 1\n\n[a]\n# late\nlate = 2\n\n[a.b]\n")];
            yield return [new LayoutKat("at the end of a document of keys", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("a", 1);
                w.WriteComment(" end");
                w.WriteEndTable();
            }, "a = 1\n# end\n")];
            yield return [new LayoutKat("at the end of a document of tables", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteInteger("k", 1);
                w.WriteEndTable();
                w.WriteComment(" end");
                w.WriteEndTable();
            }, "[s]\nk = 1\n\n# end\n")];
            yield return [new LayoutKat("at the end of a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteInteger("k", 1);
                w.WriteComment(" tail");
                w.WriteEndTable();
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteEndTable();
            }, "[s]\nk = 1\n# tail\n\n[t]\n")];
            yield return [new LayoutKat("in an empty document", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" only");
                w.WriteEndTable();
            }, "# only\n")];
            yield return [new LayoutKat("before the root table", (ref Utf8TomlWriter w) =>
            {
                w.WriteComment(" top");
                w.WriteStartTable();
                w.WriteComment(" a");
                w.WriteInteger("a", 1);
                w.WriteEndTable();
            }, "# top\n\n# a\na = 1\n")];
            yield return [new LayoutKat("before a root table that holds a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteComment(" top");
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteEndTable();
                w.WriteEndTable();
            }, "# top\n\n[s]\n")];
            yield return [new LayoutKat("before a root table whose key follows its table", (ref Utf8TomlWriter w) =>
            {
                w.WriteComment(" top");
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteEndTable();
                w.WriteInteger("x", 1);
                w.WriteEndTable();
            }, "# top\n\nx = 1\n\n[s]\n")];
            yield return [new LayoutKat("before an empty root table", (ref Utf8TomlWriter w) =>
            {
                w.WriteComment(" top");
                w.WriteStartTable();
                w.WriteEndTable();
            }, "# top\n")];
            yield return [new LayoutKat("before a root table that holds only a comment", (ref Utf8TomlWriter w) =>
            {
                w.WriteComment(" top");
                w.WriteStartTable();
                w.WriteComment(" end");
                w.WriteEndTable();
            }, "# top\n\n# end\n")];
            yield return [new LayoutKat("before a root table that holds an array of tables, unhinted", (ref Utf8TomlWriter w) =>
            {
                w.WriteComment(" top");
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "# top\n\n[[a]]\n")];
            yield return [new LayoutKat("above an array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" a");
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteEndArray();
                w.WriteComment(" b");
                w.WriteStartArray("b");
                w.WriteEndArray();
                w.WriteEndTable();
            }, "# a\na = [1]\n# b\nb = []\n")];
            yield return [new LayoutKat("above an array element", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteComment(" two");
                w.WriteInteger(2);
                w.WriteComment(" end");
                w.WriteEndArray();
                w.WriteInteger("b", 3);
                w.WriteEndTable();
            }, "a = [\n    1,\n    # two\n    2,\n    # end\n]\nb = 3\n")];
            yield return [new LayoutKat("above the first array element", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" array");
                w.WriteStartArray("a");
                w.WriteComment(" one");
                w.WriteInteger(1);
                w.WriteEndArray();
                w.WriteEndTable();
            }, "# array\na = [\n    # one\n    1,\n]\n")];
            yield return [new LayoutKat("in an empty array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteComment(" none");
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    # none\n]\n")];
            yield return [new LayoutKat("in an array after elements of every kind", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteString("q\"\\é");
                w.WriteFloat(1.5);
                w.WriteFloat(double.NaN);
                w.WriteBoolean(true);
                w.WriteOffsetDateTime(new DateTimeOffset(2024, 2, 29, 1, 2, 3, 4, TimeSpan.FromHours(-3)));
                w.WriteLocalDateTime(new DateTime(2024, 2, 29, 1, 2, 3));
                w.WriteLocalDate(new DateOnly(2024, 2, 29));
                w.WriteLocalTime(new TimeOnly(1, 2, 3));
                w.WriteStartTable();
                w.WriteInteger("k", 1);
                w.WriteStartArray("n");
                w.WriteEndArray();
                w.WriteEndTable();
                w.WriteComment(" last");
                w.WriteInteger(-2);
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    \"q\\\"\\\\é\",\n    1.5,\n    nan,\n    true,\n    2024-02-29T01:02:03.004-03:00,\n    2024-02-29T01:02:03,\n    2024-02-29,\n    01:02:03,\n    { k = 1, n = [] },\n    # last\n    -2,\n]\n")];
            yield return [new LayoutKat("in an array under a quoted key that follows a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteStartArray("a b");
                w.WriteInteger(1);
                w.WriteComment(" two");
                w.WriteInteger(2);
                w.WriteEndArray();
                w.WriteInteger("c", 3);
                w.WriteEndTable();
            }, "\"a b\" = [\n    1,\n    # two\n    2,\n]\nc = 3\n\n[t]\n")];
            yield return [new LayoutKat("in a nested array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartArray();
                w.WriteInteger(1);
                w.WriteComment(" two");
                w.WriteInteger(2);
                w.WriteEndArray();
                w.WriteInteger(3);
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [[\n        1,\n        # two\n        2,\n    ], 3]\n")];
            yield return [new LayoutKat("in a nested array and the array that holds it", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartArray();
                w.WriteComment(" one");
                w.WriteInteger(1);
                w.WriteEndArray();
                w.WriteComment(" two");
                w.WriteInteger(2);
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    [\n        # one\n        1,\n    ],\n    # two\n    2,\n]\n")];
            yield return [new LayoutKat("in a table written inline", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteComment(" k");
                w.WriteInteger("k", 2);
                w.WritePropertyName("t");
                w.WriteStartTable();
                w.WriteComment(" deep");
                w.WriteEndTable();
                w.WriteComment(" tail");
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    1,\n    # k\n    # deep\n    # tail\n    { k = 2, t = {} },\n]\n")];
            yield return [new LayoutKat("in a table written inline, with its key given", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteInteger("j", 1);
                w.WritePropertyName("k");
                w.WriteComment(" k");
                w.WriteInteger(2);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    1,\n    # k\n    { j = 1, k = 2 },\n]\n")];
            yield return [new LayoutKat("in an array inside a table written inline", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteInteger(1);
                w.WriteStartTable();
                w.WriteStartArray("b");
                w.WriteComment(" two");
                w.WriteInteger(2);
                w.WriteEndArray();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [1, { b = [\n        # two\n        2,\n    ] }]\n")];
            yield return [new LayoutKat("above the headers of an array of tables", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" array");
                w.WriteStartArray("a");
                w.WriteComment(" first");
                w.WriteStartTable();
                w.WriteComment(" k");
                w.WriteInteger("k", 1);
                w.WriteEndTable();
                w.WriteComment(" second");
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteComment(" end");
                w.WriteEndArray();
                w.WriteInteger("b", 2);
                w.WriteEndTable();
            }, "b = 2\n\n# array\n# first\n[[a]]\n# k\nk = 1\n\n# second\n[[a]]\n\n# end\n")];
            yield return [new LayoutKat("above the headers of an array of tables, hinted", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" array");
                w.WritePropertyName("a");
                w.WriteStartArrayOfTables();
                w.WriteComment(" first");
                w.WriteStartTable();
                w.WriteComment(" k");
                w.WriteInteger("k", 1);
                w.WriteEndTable();
                w.WriteComment(" second");
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteComment(" end");
                w.WriteEndArray();
                w.WriteInteger("b", 2);
                w.WriteEndTable();
            }, "b = 2\n\n# array\n# first\n[[a]]\n# k\nk = 1\n\n# second\n[[a]]\n\n# end\n")];
            yield return [new LayoutKat("above the first element of a hinted array that holds no table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" array");
                w.WritePropertyName("a");
                w.WriteStartArrayOfTables();
                w.WriteComment(" one");
                w.WriteInteger(1);
                w.WriteEndArray();
                w.WriteEndTable();
            }, "# array\na = [\n    # one\n    1,\n]\n")];
            yield return [new LayoutKat("above an array in a hinted array", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("a");
                w.WriteStartArrayOfTables();
                w.WriteComment(" one");
                w.WriteStartArray();
                w.WriteEndArray();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    # one\n    [],\n]\n")];
            yield return [new LayoutKat("in a hinted array left empty", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WritePropertyName("a");
                w.WriteStartArrayOfTables();
                w.WriteComment(" none");
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    # none\n]\n")];
            yield return [new LayoutKat("in a table first in an array that a scalar follows", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartTable();
                w.WriteComment(" k");
                w.WriteInteger("k", 1);
                w.WriteEndTable();
                w.WriteInteger(2);
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    # k\n    { k = 1 },\n    2,\n]\n")];
            yield return [new LayoutKat("over several lines", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment("a\r\nb\n\nc\rd");
                w.WriteInteger("k", 1);
                w.WriteEndTable();
            }, "#a\n#b\n#\n#c\n#d\nk = 1\n")];
            yield return [new LayoutKat("with a tab, non-ASCII text and TOML syntax", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment("\t[é] = \"\U0001F600\" # x");
                w.WriteInteger("k", 1);
                w.WriteEndTable();
            }, "#\t[é] = \"\U0001F600\" # x\nk = 1\n")];
        }
    }

    /// <summary>
    /// Verifies that a comment is written on a line of its own above what is written next, or at the end of the container
    /// that closes next, by a writer that buffers its document and by one that renders it.
    /// </summary>
    /// <param name="kat">The document and its text.</param>
    [TestMethod]
    [DynamicData(nameof(CommentRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteComment_WhenWrittenInAnyPlace_ShouldWriteItAboveWhatFollows(LayoutKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        Assert.AreEqual(kat.Expected, WriteDocument((ref Utf8TomlWriter w) => kat.Build(ref w)), "The buffered writer wrote another document.");
        Assert.AreEqual(kat.Expected, WriteRenderedDocument(kat.Build), "The rendering writer wrote another document.");
    }

    /// <summary>
    /// Verifies that text no TOML comment can hold is rejected and leaves the document as it was.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("a\u0000b", DisplayName = "null")]
    [DataRow("a\u001fb", DisplayName = "control character")]
    [DataRow("a\u007fb", DisplayName = "delete")]
    [DataRow("a\n\bb", DisplayName = "control character on a later line")]
    public void WriteComment_WhenTextCannotBeInAComment_ShouldThrowArgumentException(string text)
    {
        string written = WriteDocument((ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            Utf8TomlWriter writer = w;
            try
            {
                writer.WriteComment(text);
                Assert.Fail("The comment was accepted.");
            }
            catch (ArgumentException exception)
            {
                Assert.AreEqual("text", exception.ParamName);
            }

            w.WriteInteger("a", 1);
            w.WriteEndTable();
        });

        Assert.AreEqual("a = 1\n", written);
    }

    /// <summary>
    /// Verifies that text with an unpaired surrogate, which has no UTF-8 encoding, is rejected.
    /// </summary>
    /// <param name="surrogate">The code unit of the surrogate.</param>
    [TestMethod]
    [DataRow(0xD800, DisplayName = "high surrogate")]
    [DataRow(0xDC00, DisplayName = "low surrogate")]
    public void WriteComment_WhenTextHasUnpairedSurrogate_ShouldThrowArgumentException(int surrogate)
    {
        // An attribute argument is stored as UTF-8, which would replace the surrogate, so the text is built here.
        string text = "a" + (char)surrogate + "b";

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            writer.WriteStartTable();
            writer.WriteInteger("a", 1);
            writer.WriteComment(text);
        });

        Assert.AreEqual("text", exception.ParamName);
    }

    /// <summary>
    /// Verifies that several lines of TOML given as one comment are all commented out, which other writers did for the
    /// first line only, leaving the rest to be read as TOML.
    /// </summary>
    /// <param name="toml">The lines.</param>
    [TestMethod]
    [DataRow("a = [\n  100,\n  200,\n]", DisplayName = "array")]
    [DataRow("a = [\r\n  [\r\n    \"b\",\r\n  ],\r\n]", DisplayName = "nested array, with CRLF")]
    [DataRow("s = \"\"\"\nI\nam\n\nx = 1\"\"\"", DisplayName = "multi-line string with a blank line")]
    public void WriteComment_WhenTextIsSeveralLinesOfToml_ShouldCommentOutEachLine(string toml)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(buffer);
        writer.WriteStartTable();
        writer.WriteComment(toml);
        writer.WriteInteger("z", 1);
        writer.WriteEndTable();

        string[] lines = toml.ReplaceLineEndings("\n").Split('\n');
        Assert.AreEqual("#" + string.Join("\n#", lines) + "\nz = 1\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
        CollectionAssert.AreEqual(lines, ReadComments(buffer.WrittenSpan.ToArray()));
        Assert.HasCount(1, TomlNode.Parse(buffer.WrittenSpan)!.AsObject());
    }

    /// <summary>
    /// Verifies that a <see langword="null" /> comment is rejected.
    /// </summary>
    [TestMethod]
    public void WriteComment_WhenTextIsNull_ShouldThrowArgumentNullException()
    {
        ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            writer.WriteComment(null!);
        });

        Assert.AreEqual("text", exception.ParamName);
    }

    /// <summary>
    /// Verifies that a comment is rejected once the root table has closed, by a writer that buffers its document and by
    /// one that renders it.
    /// </summary>
    /// <param name="render">Whether the writer renders the document.</param>
    [TestMethod]
    [DataRow(false, DisplayName = "buffered")]
    [DataRow(true, DisplayName = "rendered")]
    public void WriteComment_WhenDocumentIsComplete_ShouldThrowInvalidOperationException(bool render)
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var writer = new Utf8TomlWriter(new ArrayBufferWriter<byte>());
            if (render)
                writer.BeginSerialization(new TomlWriteStack());

            writer.WriteStartTable();
            writer.WriteEndTable();
            writer.WriteComment(" late");
        });
    }

    /// <summary>
    /// Verifies that comments written before a reset do not reach the next document.
    /// </summary>
    [TestMethod]
    public void WriteComment_WhenWriterIsReset_ShouldNotReachTheNextDocument()
    {
        string written = WriteDocument((ref Utf8TomlWriter w) =>
        {
            w.WriteComment(" gone");
            w.Reset();
            w.WriteStartTable();
            w.WriteInteger("a", 1);
            w.WriteComment(" gone");
            w.Reset();
            w.WriteStartTable();
            w.WriteInteger("b", 2);
            w.WriteEndTable();
        });

        Assert.AreEqual("b = 2\n", written);
    }

    /// <summary>
    /// Verifies that a comment written before a node that writes the whole document stands above the document.
    /// </summary>
    [TestMethod]
    public void WriteComment_WhenANodeFollows_ShouldWriteItAboveTheDocument()
    {
        string written = WriteDocument((ref Utf8TomlWriter w) =>
        {
            w.WriteComment(" top");
            new Nodes.TomlObject { ["a"] = 1 }.WriteTo(w);
        });

        Assert.AreEqual("# top\n\na = 1\n", written);
    }
}
