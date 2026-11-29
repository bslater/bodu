// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8OutputSinkTests.Advance.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Serialization;

public sealed partial class Utf8OutputSinkTests
{
    /// <summary>
    /// Verifies that bytes written into the sink's span and advanced over reach a buffer writer at once and are
    /// committed, exactly as the same bytes written whole are.
    /// </summary>
    [TestMethod]
    public void Advance_WhenDestinationIsABufferWriter_ShouldWriteAndCommitAsWriteRawDoes()
    {
        var direct = new ArrayBufferWriter<byte>();
        var viaSpan = new ArrayBufferWriter<byte>();
        var directSink = new Utf8OutputSink(direct);
        var spanSink = new Utf8OutputSink(viaSpan);

        directSink.WriteRaw("key=12345\n"u8);
        "key="u8.CopyTo(spanSink.GetSpan(4));
        spanSink.Advance(4);
        "12345\n"u8.CopyTo(spanSink.GetSpan(16));
        spanSink.Advance(6);

        CollectionAssert.AreEqual(direct.WrittenSpan.ToArray(), viaSpan.WrittenSpan.ToArray());
        Assert.AreEqual(directSink.BytesCommitted, spanSink.BytesCommitted);
        Assert.AreEqual(10L, spanSink.BytesCommitted);
    }

    /// <summary>
    /// Verifies that bytes advanced over for a stream are staged, pending and uncommitted, until a flush writes them,
    /// exactly as the same bytes written whole are.
    /// </summary>
    [TestMethod]
    public void Advance_WhenDestinationIsAStream_ShouldStageTheBytesUntilAFlush()
    {
        using var destination = new MemoryStream();
        var sink = new Utf8OutputSink(destination);

        "abc"u8.CopyTo(sink.GetSpan(3));
        sink.Advance(3);
        long pending = sink.BytesPending;
        long committedBeforeFlush = sink.BytesCommitted;
        sink.Flush();

        Assert.AreEqual(3L, pending);
        Assert.AreEqual(0L, committedBeforeFlush);
        Assert.AreEqual(3L, sink.BytesCommitted);
        CollectionAssert.AreEqual("abc"u8.ToArray(), destination.ToArray());
    }
}
