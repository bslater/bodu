// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8OutputSinkTests.GetSpan.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Serialization;

public sealed partial class Utf8OutputSinkTests
{
    /// <summary>
    /// Verifies that the span the sink gives holds at least the bytes asked for, and commits nothing by itself.
    /// </summary>
    [TestMethod]
    public void GetSpan_WhenSizeIsHinted_ShouldGiveAtLeastThatManyBytesAndCommitNothing()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var sink = new Utf8OutputSink(buffer);

        Span<byte> span = sink.GetSpan(300);

        Assert.IsGreaterThanOrEqualTo(300, span.Length);
        Assert.AreEqual(0, buffer.WrittenCount);
        Assert.AreEqual(0L, sink.BytesCommitted);
    }
}
