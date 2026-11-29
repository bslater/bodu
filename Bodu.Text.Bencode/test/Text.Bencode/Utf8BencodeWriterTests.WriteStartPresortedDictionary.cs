// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriterTests.WriteStartPresortedDictionary.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;
using System.Text;
using Bodu.Text.Bencode.Serialization;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that <see cref="Utf8BencodeWriter.WriteStartPresortedDictionary" /> writes a dictionary whose keys arrive
/// in order exactly as a dictionary sorted on close would, and fails as that dictionary fails.
/// </summary>
public partial class Utf8BencodeWriterTests
{
    /// <summary>
    /// Verifies that a presorted dictionary whose keys ascend, holding a nested dictionary sorted on close, a list and
    /// a nested presorted dictionary, writes the bytes the same entries written to dictionaries sorted on close do.
    /// </summary>
    [TestMethod]
    public void WriteStartPresortedDictionary_WhenKeysAscend_ShouldWriteSameBytesAsSortedDictionary()
    {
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
            writer.WritePropertyName(new BencodeEncodedKey("cé"));
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("k", 3);
            writer.WriteEndDictionary();
            writer.WriteEndDictionary();
        });

        string sorted = Write(static writer =>
        {
            writer.WriteStartDictionary();
            writer.WritePropertyName("cé");
            writer.WriteStartDictionary();
            writer.WriteInteger("k", 3);
            writer.WriteEndDictionary();
            writer.WritePropertyName("a");
            writer.WriteStartDictionary();
            writer.WriteInteger("z", 1);
            writer.WriteInteger("b", 2);
            writer.WriteEndDictionary();
            writer.WritePropertyName("b");
            writer.WriteStartList();
            writer.WriteString("x");
            writer.WriteEndList();
            writer.WriteEndDictionary();
        });

        Assert.AreEqual(sorted, presorted);
        Assert.AreEqual("d1:ad1:bi2e1:zi1ee1:bl1:xe3:cÃ©d1:ki3eee", presorted);
    }

    /// <summary>
    /// Verifies that a key sorting before the key written before it in a presorted dictionary, which the writer's
    /// caller guarantees does not happen, throws <see cref="UnreachableException" />.
    /// </summary>
    [TestMethod]
    public void WriteStartPresortedDictionary_WhenKeySortsBeforePreviousKey_ShouldThrowUnreachableException()
    {
        var buffer = new ArrayBufferWriter<byte>();

        _ = Assert.ThrowsExactly<UnreachableException>(() =>
        {
            var writer = new Utf8BencodeWriter(buffer);
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("b", 1);
            writer.WritePropertyName("a");
        });
    }

    /// <summary>
    /// Verifies that keys compare as UTF-8 bytes in a presorted dictionary: a character beyond the Basic Multilingual
    /// Plane follows U+E000 there, though it precedes it as UTF-16, so writing them in UTF-8 order succeeds and writing
    /// them in UTF-16 order throws <see cref="UnreachableException" />.
    /// </summary>
    [TestMethod]
    public void WriteStartPresortedDictionary_WhenKeysOrderDifferentlyAsUtf16_ShouldOrderThemAsUtf8()
    {
        string written = Write(static writer =>
        {
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("", 1);
            writer.WriteInteger("\U0001F600", 2);
            writer.WriteEndDictionary();
        });

        Assert.AreEqual(Write(static writer =>
        {
            writer.WriteStartDictionary();
            writer.WriteInteger("\U0001F600", 2);
            writer.WriteInteger("", 1);
            writer.WriteEndDictionary();
        }), written);

        var buffer = new ArrayBufferWriter<byte>();
        _ = Assert.ThrowsExactly<UnreachableException>(() =>
        {
            var writer = new Utf8BencodeWriter(buffer);
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("\U0001F600", 2);
            writer.WritePropertyName("");
        });
    }

    /// <summary>
    /// Verifies that a presorted dictionary that receives a key twice - two names differing only in their unpaired
    /// surrogates, which encode to the same bytes - throws the <see cref="BencodeSerializationException" /> a dictionary
    /// sorted on close throws for the same entries, when it closes, and emits nothing.
    /// </summary>
    [TestMethod]
    public void WriteStartPresortedDictionary_WhenKeyRepeats_ShouldThrowWhenClosedAsSortedDictionaryDoes()
    {
        var sortedBuffer = new ArrayBufferWriter<byte>();
        BencodeSerializationException expected = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            var writer = new Utf8BencodeWriter(sortedBuffer);
            writer.WriteStartDictionary();
            writer.WriteInteger("b", 0);
            writer.WriteInteger("a\uDC00", 2);
            writer.WriteInteger("a\uD800", 1);
            writer.WriteEndDictionary();
        });

        var buffer = new ArrayBufferWriter<byte>();
        int depthAfterValues = -1;
        BencodeSerializationException actual = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            var writer = new Utf8BencodeWriter(buffer);
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("a\uD800", 1);
            writer.WriteInteger("a\uDC00", 2);
            writer.WriteInteger("b", 0);
            depthAfterValues = writer.CurrentDepth;
            writer.WriteEndDictionary();
        });

        Assert.AreEqual(1, depthAfterValues);
        Assert.AreEqual(expected.Message, actual.Message);
        Assert.AreEqual(0, buffer.WrittenCount);
        Assert.AreEqual(0, sortedBuffer.WrittenCount);
    }

    /// <summary>
    /// Verifies that a key repeated in a presorted dictionary during a speculative write abandons the write, which
    /// stops the converters, rather than throwing.
    /// </summary>
    [TestMethod]
    public void WriteStartPresortedDictionary_WhenKeyRepeatsDuringSpeculation_ShouldAbandonSpeculation()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);
        var stack = new BencodeWriteStack();
        writer.AttachWriteStack(stack);

        stack.BeginSpeculation();
        writer.WriteStartPresortedDictionary();
        writer.WriteInteger("a", 1);
        Assert.IsFalse(stack.HasFailure);
        writer.WritePropertyName("a");

        Assert.IsTrue(stack.IsSpeculationAbandoned);
        Assert.IsTrue(stack.HasFailure);

        stack.EndSpeculation();
        Assert.IsFalse(stack.HasFailure);
        Assert.IsFalse(stack.IsSpeculating);
        Assert.AreEqual(0, buffer.WrittenCount);
    }

    /// <summary>
    /// Verifies that a dictionary sorted on close that repeats a key during a speculative write abandons the write when
    /// it closes, and passes no byte to the destination, rather than throwing.
    /// </summary>
    [TestMethod]
    public void WriteEndDictionary_WhenKeyRepeatsDuringSpeculation_ShouldAbandonSpeculation()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);
        var stack = new BencodeWriteStack();
        writer.AttachWriteStack(stack);

        stack.BeginSpeculation();
        writer.WriteStartDictionary();
        writer.WriteInteger("a", 1);
        writer.WriteInteger("b", 2);
        writer.WriteInteger("a", 3);
        writer.WriteEndDictionary();

        Assert.IsTrue(stack.IsSpeculationAbandoned);
        Assert.AreEqual(0, buffer.WrittenCount);
        stack.EndSpeculation();
    }

    /// <summary>
    /// Verifies that the outermost presorted dictionary passes its bytes to the destination only when it closes, so a
    /// failure inside it leaves the destination untouched, as a dictionary sorted on close does.
    /// </summary>
    [TestMethod]
    public void WriteStartPresortedDictionary_WhenNestedWriteFails_ShouldEmitNothing()
    {
        var buffer = new ArrayBufferWriter<byte>();

        _ = Assert.ThrowsExactly<BencodeSerializationException>(() =>
        {
            var writer = new Utf8BencodeWriter(buffer);
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("a", 1);
            writer.WritePropertyName("b");
            writer.WriteStartDictionary();
            writer.WriteInteger("x", 1);
            writer.WriteInteger("x", 2);
            writer.WriteEndDictionary();
        });

        Assert.AreEqual(0, buffer.WrittenCount);
    }

    /// <summary>
    /// Verifies that a presorted dictionary inside a root-level list reaches the destination when it closes, after the
    /// list's opening byte and before its end, as a dictionary sorted on close does.
    /// </summary>
    [TestMethod]
    public void WriteStartPresortedDictionary_WhenInsideRootList_ShouldReachDestinationWhenClosed()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);

        writer.WriteStartList();
        Assert.AreEqual("l", Encoding.Latin1.GetString(buffer.WrittenSpan));
        writer.WriteStartPresortedDictionary();
        writer.WriteInteger("a", 1);
        Assert.AreEqual("l", Encoding.Latin1.GetString(buffer.WrittenSpan));
        writer.WriteEndDictionary();
        Assert.AreEqual("ld1:ai1ee", Encoding.Latin1.GetString(buffer.WrittenSpan));
        writer.WriteEndList();

        Assert.AreEqual("ld1:ai1eee", Encoding.Latin1.GetString(buffer.WrittenSpan));
    }
}
