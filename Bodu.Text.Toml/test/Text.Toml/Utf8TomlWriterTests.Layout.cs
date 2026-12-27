// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.Layout.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Holds a writer with a layout to one text on every route a document takes through it, and to the counts of that text.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>The layout the routes are held to.</summary>
    private static readonly TomlWriterOptions s_layoutOptions = new() { Layout = new TomlLayout { IndentSize = 2, MaxArrayWidth = 12, MaxInlineTableWidth = 17, LiteralStrings = true } };

    /// <summary>The text of <see cref="WriteLayoutDocument" /> in that layout.</summary>
    private const string LayoutDocument =
        """
        path = 'a\b'
        list = [
          100,
          200,
        ]

        [table]
        text = "0123456789"
        inner = { x = 1 }

        """;

    /// <summary>
    /// Verifies that a writer with a layout, whichever way it builds the document, gives the text of the layout and
    /// counts its bytes.
    /// </summary>
    /// <param name="render">Whether the writer renders the document as it is written, rather than buffer it.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteEndTable_WhenWriterHasALayout_ShouldWriteTheDocumentInIt(bool render)
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(output, s_layoutOptions);
        if (render)
            writer.BeginSerialization(new TomlWriteStack());

        WriteLayoutDocument(writer);

        Assert.AreEqual(LayoutDocument, Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.AreEqual(output.WrittenCount, writer.BytesCommitted);
        writer.EndSerialization();
    }

    /// <summary>
    /// Verifies that a writer over a stream holds the text of the layout until it is flushed, and gives a second
    /// document the same layout after a reset.
    /// </summary>
    [TestMethod]
    public void Flush_WhenWriterHasALayout_ShouldDeliverTheDocumentInIt()
    {
        using var stream = new MemoryStream();
        var writer = new Utf8TomlWriter(stream, s_layoutOptions);
        for (int document = 1; document <= 2; document++)
        {
            WriteLayoutDocument(writer);
            Assert.AreEqual(LayoutDocument.Length, writer.BytesPending);

            writer.Flush();
            Assert.AreEqual(LayoutDocument.Length, writer.BytesCommitted);
            Assert.AreEqual(string.Concat(Enumerable.Repeat(LayoutDocument, document)), Encoding.UTF8.GetString(stream.ToArray()));
            writer.Reset();
        }
    }

    /// <summary>
    /// Verifies that seeded random documents have the same text in a layout whether the writer renders them or buffers
    /// them.
    /// </summary>
    [TestMethod]
    public void BeginSerialization_WhenRandomDocumentsHaveALayout_ShouldMatchTheBufferedWriter()
    {
        int documents = 0;
        for (int seed = 0; seed < RandomDocumentCount; seed++)
        {
            byte[] document = CreateRandomCommentedDocument(seed, []);
            if (document.Length == 0)
                continue;

            documents++;
            string[] texts = new string[2];
            for (int route = 0; route < 2; route++)
            {
                var output = new ArrayBufferWriter<byte>();
                var writer = new Utf8TomlWriter(output, s_layoutOptions);
                if (route == 1)
                    writer.BeginSerialization(new TomlWriteStack());

                TomlNode.Parse(document, new TomlNodeOptions { PreserveComments = true })!.WriteTo(writer);
                writer.EndSerialization();
                texts[route] = Encoding.UTF8.GetString(output.WrittenSpan);
            }

            Assert.AreEqual(texts[0], texts[1], $"Seed {seed}");
        }

        Assert.IsGreaterThan(RandomDocumentCount / 4, documents);
    }

    /// <summary>
    /// Writes the document <see cref="LayoutDocument" /> is the text of.
    /// </summary>
    /// <param name="writer">The writer.</param>
    private static void WriteLayoutDocument(Utf8TomlWriter writer)
    {
        writer.WriteStartTable();
        writer.WriteString("path", @"a\b");
        writer.WritePropertyName("list");
        writer.WriteStartArray();
        writer.WriteInteger(100);
        writer.WriteInteger(200);
        writer.WriteEndArray();
        writer.WritePropertyName("table");
        writer.WriteStartTable();
        writer.WriteString("text", "0123456789");
        writer.WritePropertyName("inner");
        writer.WriteStartTable();
        writer.WriteInteger("x", 1);
        writer.WriteEndTable();
        writer.WriteEndTable();
        writer.WriteEndTable();
    }
}
