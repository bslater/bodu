// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteStartInlineArray.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Contains the member tests for <see cref="Utf8TomlWriter.WriteStartInlineArray()" />.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Gets a document for every kind of array, with the text it has when the array starts as an inline one.
    /// </summary>
    /// <value>One row per kind.</value>
    public static IEnumerable<object[]> InlineArrayRows
    {
        get
        {
            yield return [new LayoutKat("tables", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineArray("a");
                w.WriteStartTable();
                w.WriteInteger("x", 1);
                w.WriteEndTable();
                w.WriteStartTable();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteInlineComment(" end");
                w.WriteEndTable();
            }, "a = [{ x = 1 }, {}] # end\n")];
            yield return [new LayoutKat("scalars", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineArray("a");
                w.WriteInteger(1);
                w.WriteStartInlineArray();
                w.WriteInteger(2);
                w.WriteEndArray();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [1, [2]]\n")];
            yield return [new LayoutKat("empty", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineArray("a");
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = []\n")];
            yield return [new LayoutKat("comment before a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineArray("a");
                w.WriteComment(" first");
                w.WriteStartTable();
                w.WriteInteger("x", 1);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    # first\n    { x = 1 },\n]\n")];
            yield return [new LayoutKat("comment after a table", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartInlineArray("a");
                w.WriteStartTable();
                w.WriteInteger("x", 1);
                w.WriteEndTable();
                w.WriteComment(" last");
                w.WriteEndArray();
                w.WriteEndTable();
            }, "a = [\n    { x = 1 },\n    # last\n]\n")];
            yield return [new LayoutKat("in an array of tables", (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArray("s");
                w.WriteStartTable();
                w.WriteStartInlineArray("a");
                w.WriteStartTable();
                w.WriteInteger("x", 1);
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
                w.WriteEndArray();
                w.WriteEndTable();
            }, "[[s]]\na = [{ x = 1 }]\n")];
        }
    }

    /// <summary>
    /// Verifies that an array started as an inline one is written on its key's line even when it holds only tables, by a
    /// writer that buffers the document and by one that renders it.
    /// </summary>
    /// <param name="kat">The document and its text.</param>
    [TestMethod]
    [DynamicData(nameof(InlineArrayRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void WriteStartInlineArray_WhenArrayIsWritten_ShouldStayOnItsLine(LayoutKat kat)
    {
        Assert.AreEqual(kat.Expected, WriteDocument((ref Utf8TomlWriter w) => kat.Build(ref w)));
        Assert.AreEqual(kat.Expected, WriteRenderedDocument(kat.Build));
    }

    /// <summary>
    /// Verifies that an inline array cannot be the root of a document.
    /// </summary>
    /// <param name="render">Whether the writer renders the document as it is written, rather than buffer it.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteStartInlineArray_WhenArrayIsTheRoot_ShouldThrowInvalidOperationException(bool render)
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            Utf8TomlWriter writer = CreateWriter(render, maxDepth: 0);
            writer.WriteStartInlineArray();
        });
    }
}
