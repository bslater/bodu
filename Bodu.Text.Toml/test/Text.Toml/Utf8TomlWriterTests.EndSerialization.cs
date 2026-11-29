// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.EndSerialization.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using Bodu.Text.Toml.Serialization;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies that <see cref="Utf8TomlWriter.EndSerialization" /> hands the writer's state back for the next writer on
/// the thread empty, however its document ended, and that writers that overlap on a thread, or run on many threads, keep
/// their documents apart.
/// </summary>
public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// Verifies that after a rendering writer's document is abandoned with open sections, a pending key, late lines and
    /// a buffered array, the next writer on the thread, which reuses the state, writes its document as a new writer
    /// does.
    /// </summary>
    /// <param name="render">Whether the next writer renders its document.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EndSerialization_WhenTheDocumentWasAbandoned_ShouldLeaveTheNextWriterEmpty(bool render)
    {
        WriteAbandonedDocument(new ArrayBufferWriter<byte>(), AbandonedTexts("abandoned"));

        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(buffer);
        if (render)
            writer.BeginSerialization(new TomlWriteStack());

        try
        {
            Assert.AreEqual(0, writer.Depth);
            Assert.AreEqual(TomlLimits.AbsoluteMaxDepth, writer.EffectiveMaxDepth);
            if (!render)
                Assert.IsNull(writer.WriteStack);

            writer.WriteStartTable();
            writer.WriteInteger("a", 1);
            writer.WriteEndTable();

            Assert.AreEqual("a = 1\n", s_utf8.GetString(buffer.WrittenSpan));
            Assert.AreEqual(6, writer.BytesCommitted);
        }
        finally
        {
            if (render)
                writer.EndSerialization();
        }
    }

    /// <summary>
    /// Verifies that a rendering writer constructed while another on the same thread is writing, as a converter that
    /// serializes another value constructs one, keeps its document apart from the first, before and after either ends.
    /// </summary>
    [TestMethod]
    public void EndSerialization_WhenWritersOverlap_ShouldKeepEachDocumentApart()
    {
        var outerBuffer = new ArrayBufferWriter<byte>();
        var outer = new Utf8TomlWriter(outerBuffer);
        outer.BeginSerialization(new TomlWriteStack());
        try
        {
            outer.WriteStartTable();
            outer.WriteStartTable("section");
            outer.WriteString("s", "outer");

            string inner = WriteRenderedDocument((ref Utf8TomlWriter w) =>
            {
                w.WriteStartTable();
                w.WriteStartTable("t");
                w.WriteEndTable();
                w.WriteInteger("late", 2);
                w.WriteEndTable();
            });

            outer.WriteEndTable();
            outer.WriteInteger("after", 3);
            outer.WriteEndTable();

            Assert.AreEqual("late = 2\n\n[t]\n", inner);
            Assert.AreEqual("after = 3\n\n[section]\ns = \"outer\"\n", s_utf8.GetString(outerBuffer.WrittenSpan));
        }
        finally
        {
            outer.EndSerialization();
        }

        Assert.AreEqual("x = 1\n", WriteRenderedDocument((ref Utf8TomlWriter w) =>
        {
            w.WriteStartTable();
            w.WriteInteger("x", 1);
            w.WriteEndTable();
        }));
    }

    /// <summary>
    /// Verifies that the state handed back keeps none of the keys, values and destination of the document it held,
    /// which become collectible once the writer has ended.
    /// </summary>
    [TestMethod]
    public void EndSerialization_WhenTheDocumentHeldValues_ShouldNotKeepThemAlive()
    {
        WeakReference[] references = WriteAbandonedDocumentAndTrack();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        for (int i = 0; i < references.Length; i++)
            Assert.IsFalse(references[i].IsAlive, $"Reference {i} is still reachable after the writer ended.");
    }

    /// <summary>
    /// Verifies that rendering writers on many threads at once each write the document one thread alone writes.
    /// </summary>
    [TestMethod]
    public void EndSerialization_WhenManyThreadsWrite_ShouldWriteEachDocumentAsOneThreadDoes()
    {
        const int Documents = 400;
        string[] expected = new string[Documents];
        for (int i = 0; i < Documents; i++)
            expected[i] = WriteNumberedDocument(i);

        var written = new ConcurrentDictionary<int, string>();
        Parallel.For(0, Documents, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            written[i] = WriteNumberedDocument(i);
        });

        for (int i = 0; i < Documents; i++)
            Assert.AreEqual(expected[i], written[i], $"Document {i} differs when written on many threads.");
    }

    /// <summary>
    /// Writes a document whose layout depends on a number, through a rendering writer: late lines, a section, an array
    /// of tables and a buffered array, interleaved with documents written on the same thread by other writers.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The document text.</returns>
    private static string WriteNumberedDocument(int number) =>
        WriteRenderedDocument((ref Utf8TomlWriter w) =>
        {
            string text = number.ToString(CultureInfo.InvariantCulture);
            w.WriteStartTable();
            w.WriteStartTable("s" + text);
            w.WriteInteger("n", number);
            w.WriteEndTable();
            w.WriteString("late", text);
            w.WritePropertyName("items");
            w.WriteStartArrayOfTables();
            for (int i = 0; i < number % 4; i++)
            {
                w.WriteStartTable();
                w.WriteInteger("i", i);
                w.WriteEndTable();
            }

            w.WriteEndArray();
            w.WriteStartArray("buffered");
            w.WriteStartTable();
            w.WriteString("v", text);
            w.WriteEndTable();
            w.WriteEndArray();
            w.WriteEndTable();
        });

    /// <summary>
    /// Writes part of a document through a rendering writer and ends the writer without closing it: an open section
    /// with a key pending, late lines, keys in the key stack and a buffered array holding a string.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <param name="texts">The seven keys and values written, from <see cref="AbandonedTexts" />.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WriteAbandonedDocument(IBufferWriter<byte> destination, string[] texts)
    {
        var writer = new Utf8TomlWriter(destination);
        writer.BeginSerialization(new TomlWriteStack());
        try
        {
            writer.WriteStartTable();
            writer.WriteStartTable(texts[0]);
            writer.WriteEndTable();
            writer.WriteString(texts[1], texts[2]);
            writer.WriteStartArray(texts[3]);
            writer.WriteStartTable();
            writer.WriteString(texts[4], texts[5]);
            writer.WritePropertyName(texts[6]);
        }
        finally
        {
            writer.EndSerialization();
        }
    }

    /// <summary>
    /// Makes the seven keys and values an abandoned document is written with, each a new string.
    /// </summary>
    /// <param name="text">The text the strings are made from.</param>
    /// <returns>The strings.</returns>
    private static string[] AbandonedTexts(string text) =>
        [.. new[] { "-section", "-late", "-value", "-array", "-key", "-buffered", "-pending" }.Select(suffix => text + suffix)];

    /// <summary>
    /// Writes an abandoned document from strings and a destination made for it, and returns weak references to them.
    /// </summary>
    /// <returns>Weak references to each key and value written and to the destination.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] WriteAbandonedDocumentAndTrack()
    {
        string[] texts = AbandonedTexts(new string('q', 12));
        var destination = new ArrayBufferWriter<byte>();
        WriteAbandonedDocument(destination, texts);
        return [.. texts.Select(text => new WeakReference(text)), new WeakReference(destination)];
    }
}
