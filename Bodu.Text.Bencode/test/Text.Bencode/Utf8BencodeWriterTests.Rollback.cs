// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeWriterTests.Rollback.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies that <see cref="Utf8BencodeWriter.Rollback(in Utf8BencodeWriter.Checkpoint)" /> withdraws everything
/// written since <see cref="Utf8BencodeWriter.CreateCheckpoint" />, so the value can be written again.
/// </summary>
public partial class Utf8BencodeWriterTests
{
    /// <summary>
    /// Verifies that withdrawing a dictionary value left open, with a nested list, a nested dictionary and recorded
    /// entries, restores the enclosing dictionary's pending key, so writing the value again gives the bytes writing it
    /// once does.
    /// </summary>
    [TestMethod]
    public void Rollback_WhenValueLeftOpen_ShouldWithdrawItAndRestorePendingKey()
    {
        string withdrawn = Write(static writer =>
        {
            writer.WriteStartDictionary();
            writer.WriteInteger("z", 9);
            writer.WritePropertyName("m");
            Utf8BencodeWriter.Checkpoint checkpoint = writer.CreateCheckpoint();
            writer.WriteStartPresortedDictionary();
            writer.WriteInteger("a", 1);
            writer.WritePropertyName("b");
            writer.WriteStartList();
            writer.WriteStartDictionary();
            writer.WriteInteger("q", 1);
            writer.Rollback(in checkpoint);

            Assert.AreEqual(1, writer.CurrentDepth);
            writer.WriteStartDictionary();
            writer.WriteInteger("y", 2);
            writer.WriteInteger("x", 1);
            writer.WriteEndDictionary();
            writer.WriteInteger("a", 0);
            writer.WriteEndDictionary();
        });

        string direct = Write(static writer =>
        {
            writer.WriteStartDictionary();
            writer.WriteInteger("z", 9);
            writer.WritePropertyName("m");
            writer.WriteStartDictionary();
            writer.WriteInteger("y", 2);
            writer.WriteInteger("x", 1);
            writer.WriteEndDictionary();
            writer.WriteInteger("a", 0);
            writer.WriteEndDictionary();
        });

        Assert.AreEqual(direct, withdrawn);
        Assert.AreEqual("d1:ai0e1:md1:xi1e1:yi2ee1:zi9ee", withdrawn);
    }

    /// <summary>
    /// Verifies that withdrawing a value already completed - a dictionary or an integer, under a key of a dictionary
    /// sorted on close or of a presorted one - restores the key as pending, so writing another value for it gives the
    /// bytes writing that value once does.
    /// </summary>
    /// <param name="presorted">Whether the enclosing dictionary is presorted.</param>
    /// <param name="dictionaryValue">Whether the withdrawn value is a dictionary rather than an integer.</param>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void Rollback_WhenValueWasCompleted_ShouldWithdrawItAndRestorePendingKey(bool presorted, bool dictionaryValue)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);

        if (presorted)
            writer.WriteStartPresortedDictionary();
        else
            writer.WriteStartDictionary();

        writer.WriteInteger("a", 1);
        writer.WritePropertyName("m");
        Utf8BencodeWriter.Checkpoint checkpoint = writer.CreateCheckpoint();
        if (dictionaryValue)
        {
            writer.WriteStartDictionary();
            writer.WriteInteger("q", 7);
            writer.WriteEndDictionary();
        }
        else
        {
            writer.WriteInteger(7);
        }

        writer.Rollback(in checkpoint);
        writer.WriteString("v");
        writer.WriteInteger("z", 2);
        writer.WriteEndDictionary();

        Assert.AreEqual("d1:ai1e1:m1:v1:zi2ee", Encoding.Latin1.GetString(buffer.WrittenSpan));
    }

    /// <summary>
    /// Verifies that withdrawing a root value restores the root, so a single-root writer accepts the root value again.
    /// </summary>
    [TestMethod]
    public void Rollback_WhenCheckpointAtRoot_ShouldAcceptRootValueAgain()
    {
        string written = Write(static writer =>
        {
            Utf8BencodeWriter.Checkpoint checkpoint = writer.CreateCheckpoint();
            writer.WriteStartDictionary();
            writer.WriteInteger("b", 1);
            writer.Rollback(in checkpoint);

            Assert.AreEqual(0, writer.CurrentDepth);
            writer.WriteStartDictionary();
            writer.WriteInteger("a", 2);
            writer.WriteEndDictionary();
        });

        Assert.AreEqual("d1:ai2ee", written);
    }

    /// <summary>
    /// Verifies that withdrawing a value written as a list element leaves the elements before it, which a root-level
    /// list has already passed to the destination.
    /// </summary>
    [TestMethod]
    public void Rollback_WhenValueInRootList_ShouldKeepElementsBeforeIt()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);

        writer.WriteStartList();
        writer.WriteInteger(1);
        Utf8BencodeWriter.Checkpoint checkpoint = writer.CreateCheckpoint();
        writer.WriteStartDictionary();
        writer.WriteString("k", "v");
        writer.Rollback(in checkpoint);
        writer.WriteInteger(2);
        writer.WriteEndList();

        Assert.AreEqual("li1ei2ee", Encoding.Latin1.GetString(buffer.WrittenSpan));
    }
}
