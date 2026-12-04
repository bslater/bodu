// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.WriteStartArrayOfTables.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="Utf8TomlWriter.WriteStartArrayOfTables" /> starts the array
/// <see cref="Utf8TomlWriter.WriteStartArray()" /> starts, which a rendering writer writes section by section when it
/// is a table member, with the same checks and the same document.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Verifies that an array of tables started this way is written as a run of <c>[[header]]</c> sections, as the
    /// buffered writer writes it, either side of the eight levels a rendering writer has room for before its level
    /// stack grows.
    /// </summary>
    /// <param name="depth">The number of tables the array is nested in, the root among them.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(12)]
    public void WriteStartArrayOfTables_WhenEveryElementIsATable_ShouldWriteWhatTheBufferedWriterWrites(int depth)
    {
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            for (int i = 1; i < depth; i++)
                w.WriteStartTable("t" + i.ToString(CultureInfo.InvariantCulture));

            w.WritePropertyName("items");
            w.WriteStartArrayOfTables();
            for (int i = 0; i < 3; i++)
            {
                w.WriteStartTable();
                w.WriteInteger("n", i);
                w.WriteEndTable();
            }

            w.WriteEndArray();
            for (int i = 0; i < depth; i++)
                w.WriteEndTable();
        };

        Assert.AreEqual(WriteDocument((ref Utf8TomlWriter w) => build(ref w)), WriteRenderedDocument(build));
    }

    /// <summary>
    /// Verifies that an array started this way inside an inline array is written inline, as the buffered writer writes
    /// it.
    /// </summary>
    [TestMethod]
    public void WriteStartArrayOfTables_WhenInsideAnInlineArray_ShouldWriteAnInlineArray()
    {
        DocumentBuild build = (ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.WriteStartArray("outer");
            w.WriteStartArrayOfTables();
            w.WriteStartTable();
            w.WriteInteger("n", 1);
            w.WriteEndTable();
            w.WriteEndArray();
            w.WriteEndArray();
            w.WriteEndTable();
        };

        string expected = WriteDocument((ref Utf8TomlWriter w) => build(ref w));

        Assert.AreEqual("outer = [[{ n = 1 }]]\n", expected);
        Assert.AreEqual(expected, WriteRenderedDocument(build));
    }

    /// <summary>
    /// Verifies that an array started this way as the document root throws <see cref="InvalidOperationException" />,
    /// as <see cref="Utf8TomlWriter.WriteStartArray()" /> does, from a rendering writer and a buffering one.
    /// </summary>
    /// <param name="render">Whether the writer renders its document.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteStartArrayOfTables_WhenWrittenAtTheRoot_ShouldThrowInvalidOperationException(bool render)
    {
        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            DocumentBuild build = (ref Utf8TomlWriter w) => w.WriteStartArrayOfTables();
            _ = render ? WriteRenderedDocument(build) : WriteDocument((ref Utf8TomlWriter w) => build(ref w));
        });

        Assert.AreEqual(TomlResourceStrings.Op_Invalid_WriterRootMustBeTable, ex.Message);
    }

    /// <summary>
    /// Verifies that an array started this way in a table with no pending key throws
    /// <see cref="InvalidOperationException" />, as <see cref="Utf8TomlWriter.WriteStartArray()" /> does, from a
    /// rendering writer and a buffering one.
    /// </summary>
    /// <param name="render">Whether the writer renders its document.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteStartArrayOfTables_WhenTheTableHasNoPendingKey_ShouldThrowInvalidOperationException(bool render)
    {
        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            DocumentBuild build = (ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartArrayOfTables();
            };
            _ = render ? WriteRenderedDocument(build) : WriteDocument((ref Utf8TomlWriter w) => build(ref w));
        });

        Assert.AreEqual(TomlResourceStrings.Op_Invalid_WriterValueWithoutKey, ex.Message);
    }

    /// <summary>
    /// Verifies that an array started this way past the maximum depth throws <see cref="TomlSerializationException" />
    /// with the writer's message, from a rendering writer and a buffering one.
    /// </summary>
    /// <param name="render">Whether the writer renders its document.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteStartArrayOfTables_WhenNestedPastTheMaxDepth_ShouldThrowTomlSerializationException(bool render)
    {
        TomlSerializationException ex = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            var buffer = new System.Buffers.ArrayBufferWriter<byte>();
            var writer = new Utf8TomlWriter(buffer, new TomlWriterOptions { MaxDepth = 1 });
            if (render)
                writer.BeginSerialization(new Serialization.TomlWriteStack());

            try
            {
                writer.WriteStartTable();
                writer.WritePropertyName("items");
                writer.WriteStartArrayOfTables();
            }
            finally
            {
                if (render)
                    writer.EndSerialization();
            }
        });

        Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterMaxDepthExceeded, 1), ex.Message);
    }
}
