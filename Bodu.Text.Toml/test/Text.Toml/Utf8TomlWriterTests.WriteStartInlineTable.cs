// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteStartInlineTable.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Contains the member tests for <see cref="Utf8TomlWriter.WriteStartInlineTable()" />.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Gets a document for every place a table can start, with the text it has when the table starts as an inline one.
    /// </summary>
    /// <value>One row per place.</value>
    public static IEnumerable<object[]> InlineTableRows
    {
        get
        {
            yield return [new LayoutKat("member", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineTable("t");
                w.WriteInteger("a", 1);
                w.WriteString("b", "x");
                w.WriteEndTable();
                w.WriteEndTable();
            }, "t = { a = 1, b = \"x\" }\n")];
            yield return [new LayoutKat("empty member", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineTable("t");
                w.WriteEndTable();
                w.WriteEndTable();
            }, "t = {}\n")];
            yield return [new LayoutKat("root", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartInlineTable();
                w.WriteInteger("a", 1);
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteEndTable();
            }, "a = 1\n\n[t]\n")];
            yield return [new LayoutKat("containers inside", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineTable("t");
                w.WriteStartTable("inner");
                w.WriteInteger("a", 1);
                w.WriteEndTable();
                w.WriteStartArray("list");
                w.WriteStartTable();
                w.WriteInteger("b", 2);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
                w.WriteEndTable();
            }, "t = { inner = { a = 1 }, list = [{ b = 2 }] }\n")];
            yield return [new LayoutKat("after a section", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("s");
                w.WriteInteger("k", 1);
                w.WriteStartTable("deep");
                w.WriteEndTable();
                w.WriteStartInlineTable("t");
                w.WriteInteger("a", 1);
                w.WriteEndTable();
                w.WriteEndTable();
                w.WriteStartInlineTable("u");
                w.WriteInteger("b", 2);
                w.WriteEndTable();
                w.WriteEndTable();
            }, "u = { b = 2 }\n\n[s]\nk = 1\nt = { a = 1 }\n\n[s.deep]\n")];
            yield return [new LayoutKat("first element", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartInlineTable();
                w.WriteInteger("x", 1);
                w.WriteEndTable();
                w.WriteStartTable();
                w.WriteInteger("x", 2);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [{ x = 1 }, { x = 2 }]\n")];
            yield return [new LayoutKat("later element", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("a");
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteStartInlineTable();
                w.WriteInteger("x", 2);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [{}, { x = 2 }]\n")];
            yield return [new LayoutKat("quoted key", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineTable("a b");
                w.WriteInteger("c d", 1);
                w.WriteEndTable();
                w.WriteEndTable();
            }, "\"a b\" = { \"c d\" = 1 }\n")];
            yield return [new LayoutKat("comments around", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteInteger("k", 1);
                w.WriteComment(" above");
                w.WriteStartInlineTable("t");
                w.WriteInlineComment(" at the end");
                w.WriteInteger("a", 1);
                w.WriteEndTable();
                w.WriteComment(" below");
                w.WriteEndTable();
            }, "k = 1\n# above\nt = { a = 1 } # at the end\n# below\n")];
            yield return [new LayoutKat("comments inside", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteComment(" above");
                w.WriteStartInlineTable("t");
                w.WriteInteger("a", 1);
                w.WriteInlineComment(" of a");
                w.WriteStartArray("list");
                w.WriteComment(" of an element");
                w.WriteInteger(2);
                w.WriteEndArray();
                w.WriteComment(" last");
                w.WriteEndTable();
                w.WriteEndTable();
            }, "# above\n# of a\n# last\nt = { a = 1, list = [\n    # of an element\n    2,\n] }\n")];
        }
    }

    /// <summary>
    /// Verifies that a table started as an inline one is written on its key's line wherever it could otherwise be a
    /// section, by a writer that buffers the document and by one that renders it.
    /// </summary>
    /// <param name="kat">The document and its text.</param>
    [TestMethod]
    [DynamicData(nameof(InlineTableRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteStartInlineTable_WhenTableIsWritten_ShouldStayOnItsLine(LayoutKat kat)
    {
        Assert.AreEqual(kat.Expected, WriteDocument((ref Utf8TomlWriter w) => kat.Build(ref w)));
        Assert.AreEqual(kat.Expected, WriteRenderedDocument(kat.Build));
    }

    /// <summary>
    /// Verifies that an inline table cannot start in a table that has no pending property name.
    /// </summary>
    /// <param name="render">Whether the writer renders the document as it is written, rather than buffer it.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteStartInlineTable_WhenTableHasNoPendingName_ShouldThrowInvalidOperationException(bool render)
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            Utf8TomlWriter writer = CreateWriter(render, maxDepth: 0);
            writer.WriteStartTable();
            writer.WriteStartInlineTable();
        });
    }

    /// <summary>
    /// Verifies that an inline table past the maximum depth is refused, and that its key can then take another value.
    /// </summary>
    /// <param name="render">Whether the writer renders the document as it is written, rather than buffer it.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteStartInlineTable_WhenDepthIsExceeded_ShouldThrowTomlSerializationException(bool render)
    {
        var output = new ArrayBufferWriter<byte>();
        Utf8TomlWriter writer = CreateWriter(render, maxDepth: 1, output);
        writer.WriteStartTable();
        writer.WritePropertyName("t");
        TomlSerializationException? exception = null;
        try
        {
            writer.WriteStartInlineTable();
        }
        catch (TomlSerializationException caught)
        {
            exception = caught;
        }

        writer.WriteInteger(1);
        writer.WriteEndTable();

        Assert.IsNotNull(exception);
        Assert.AreEqual("t = 1\n", s_utf8.GetString(output.WrittenSpan));
    }

    /// <summary>
    /// Verifies that ending the enclosing table, or writing a second name, while the value of a member asked for inline
    /// is still to be written fails as it does for any other member.
    /// </summary>
    /// <param name="endTable">Whether to end the table rather than write a name.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteEndTable_WhenInlineMemberHasNoValue_ShouldThrowWhatAnyMemberDoes(bool endTable)
    {
        InvalidOperationException expected = Assert.ThrowsExactly<InvalidOperationException>(() => WriteMemberWithoutValue(style: null, endTable));
        InvalidOperationException actual = Assert.ThrowsExactly<InvalidOperationException>(() => WriteMemberWithoutValue(new TomlStyleAttribute { Inline = true }, endTable));

        Assert.AreEqual(expected.Message, actual.Message);
    }

    /// <summary>
    /// Writes the name of a member, asks for its value inline, and leaves it without one.
    /// </summary>
    /// <param name="style">The member's style, or <see langword="null" /> when it has none.</param>
    /// <param name="endTable">Whether to end the table rather than write a second name.</param>
    private static void WriteMemberWithoutValue(TomlStyleAttribute? style, bool endTable)
    {
        Utf8TomlWriter writer = CreateWriter(render: true, maxDepth: 0);
        writer.WriteStartTable();
        writer.WritePropertyName("t");
        if (style is not null)
            _ = writer.BeginStyle(style);

        if (endTable)
            writer.WriteEndTable();
        else
            writer.WritePropertyName("u");
    }

    /// <summary>
    /// Creates a writer.
    /// </summary>
    /// <param name="render">Whether the writer renders the document as it is written, rather than buffer it.</param>
    /// <param name="maxDepth">The maximum depth, or zero for the default.</param>
    /// <param name="output">The destination, or <see langword="null" /> for one that is not read.</param>
    /// <returns>The writer.</returns>
    private static Utf8TomlWriter CreateWriter(bool render, int maxDepth, ArrayBufferWriter<byte>? output = null)
    {
        var writer = new Utf8TomlWriter(output ?? new ArrayBufferWriter<byte>(), new TomlWriterOptions { MaxDepth = maxDepth });
        if (render)
            writer.BeginSerialization(new TomlWriteStack());

        return writer;
    }
}
