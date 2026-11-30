// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriterTests.WriteStartKeyOrderedDictionary.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Bencode.Serialization;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that <see cref="Utf8BencodeWriter.WriteStartKeyOrderedDictionary" /> writes a dictionary whose keys arrive
/// in strictly ascending order exactly as a presorted dictionary, and a dictionary sorted on close, would, without
/// checking the order of its keys.
/// </summary>
public partial class Utf8BencodeWriterTests
{
    /// <summary>
    /// Verifies that a key-ordered dictionary whose keys ascend, holding a nested dictionary sorted on close, a list,
    /// a nested presorted dictionary and a nested key-ordered one, writes the bytes a presorted dictionary holding the
    /// same entries writes.
    /// </summary>
    [TestMethod]
    public void WriteStartKeyOrderedDictionary_WhenKeysAscend_ShouldWriteSameBytesAsPresortedDictionary()
    {
        string keyOrdered = Write(static writer =>
        {
            writer.WriteStartKeyOrderedDictionary();
            writer.WritePropertyName(new BencodeEncodedKey("a"));
            writer.WriteStartDictionary();
            writer.WriteInteger("z", 1);
            writer.WriteInteger("b", 2);
            writer.WriteEndDictionary();
            writer.WritePropertyName(new BencodeEncodedKey("b"));
            writer.WriteStartList();
            writer.WriteString("x");
            writer.WriteEndList();
            writer.WritePropertyName(new BencodeEncodedKey("cé"));
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("k", 3);
            writer.WriteEndDictionary();
            writer.WritePropertyName(new BencodeEncodedKey("d"));
            writer.WriteStartKeyOrderedDictionary();
            writer.WritePropertyName(new BencodeEncodedKey("m"));
            writer.WriteInteger(4);
            writer.WritePropertyName(new BencodeEncodedKey("n"));
            writer.WriteString("y");
            writer.WriteEndDictionary();
            writer.WriteEndDictionary();
        });

        string presorted = Write(static writer =>
        {
            writer.WriteStartPresortedDictionary();
            writer.WritePropertyName("a");
            writer.WriteStartDictionary();
            writer.WriteInteger("z", 1);
            writer.WriteInteger("b", 2);
            writer.WriteEndDictionary();
            writer.WritePropertyName("b");
            writer.WriteStartList();
            writer.WriteString("x");
            writer.WriteEndList();
            writer.WritePropertyName("cé");
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("k", 3);
            writer.WriteEndDictionary();
            writer.WritePropertyName("d");
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("m", 4);
            writer.WriteString("n", "y");
            writer.WriteEndDictionary();
            writer.WriteEndDictionary();
        });

        Assert.AreEqual(presorted, keyOrdered);
        Assert.AreEqual("d1:ad1:bi2e1:zi1ee1:bl1:xe3:cÃ©d1:ki3ee1:dd1:mi4e1:n1:yee", keyOrdered);
    }

    /// <summary>
    /// Verifies that a key-ordered dictionary does not check the order of its keys, which its caller guarantees: keys
    /// written out of order, or twice, are written as they come, where a presorted dictionary would throw or report
    /// the repeated key.
    /// </summary>
    [TestMethod]
    public void WriteStartKeyOrderedDictionary_WhenKeysDoNotAscend_ShouldWriteThemAsTheyCome()
    {
        string written = Write(static writer =>
        {
            writer.WriteStartKeyOrderedDictionary();
            writer.WriteInteger("b", 1);
            writer.WriteInteger("a", 2);
            writer.WriteInteger("a", 3);
            writer.WriteEndDictionary();
        });

        Assert.AreEqual("d1:bi1e1:ai2e1:ai3ee", written);
    }

    /// <summary>
    /// Verifies that the outermost key-ordered dictionary passes its bytes to the destination only when it closes, so a
    /// failure inside it leaves the destination untouched, and a later dictionary on a new writer writes as usual.
    /// </summary>
    [TestMethod]
    public void WriteStartKeyOrderedDictionary_WhenNestedWriteFails_ShouldEmitNothing()
    {
        var buffer = new ArrayBufferWriter<byte>();

        _ = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            var writer = new Utf8BencodeWriter(buffer);
            writer.WriteStartKeyOrderedDictionary();
            writer.WriteInteger("a", 1);
            writer.WritePropertyName("b");
            writer.WriteStartDictionary();
            writer.WriteInteger("x", 1);
            writer.WriteInteger("x", 2);
            writer.WriteEndDictionary();
        });

        Assert.AreEqual(0, buffer.WrittenCount);
        Assert.AreEqual("d1:ai1ee", Write(static writer =>
        {
            writer.WriteStartKeyOrderedDictionary();
            writer.WriteInteger("a", 1);
            writer.WriteEndDictionary();
        }));
    }

    /// <summary>
    /// Verifies that a key-ordered dictionary written during a speculative write that is abandoned and rolled back
    /// leaves the writer as it was before it, so the same entries then written to a dictionary sorted on close produce
    /// the bytes that dictionary alone produces.
    /// </summary>
    [TestMethod]
    public void WriteStartKeyOrderedDictionary_WhenSpeculationIsAbandoned_ShouldRollBackCleanly()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);
        var stack = new BencodeWriteStack();
        writer.AttachWriteStack(stack);
        Utf8BencodeWriter.Checkpoint checkpoint = writer.CreateCheckpoint();

        stack.BeginSpeculation();
        writer.WriteStartKeyOrderedDictionary();
        writer.WriteInteger("a", 1);
        stack.AbandonSpeculation();
        stack.EndSpeculation();
        writer.Rollback(in checkpoint);

        writer.WriteStartDictionary();
        writer.WriteInteger("b", 2);
        writer.WriteInteger("a", 1);
        writer.WriteEndDictionary();

        Assert.AreEqual("d1:ai1e1:bi2ee", Encoding.Latin1.GetString(buffer.WrittenSpan));
    }
}
