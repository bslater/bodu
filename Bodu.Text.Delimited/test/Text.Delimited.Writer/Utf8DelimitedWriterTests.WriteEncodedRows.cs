// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DelimitedWriterTests.WriteEncodedRows.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Delimited.Writer;

public partial class Utf8DelimitedWriterTests
{
    /// <summary>
    /// Verifies that rows encoded ahead, a header and a record, are written as they are, and leave the writer as writing
    /// them through its public members does: the header written, a row written, and the next record written alone.
    /// </summary>
    [TestMethod]
    public void WriteEncodedRows_WhenTheRowsIncludeTheHeader_ShouldWriteThemAndLeaveTheWriterAsThePublicMembersDo()
    {
        var encodedBuffer = new ArrayBufferWriter<byte>();
        var encoded = new Utf8DelimitedWriter(encodedBuffer);
        bool headerPendingBefore = encoded.HeaderPending;
        bool rowWrittenBefore = encoded.RowWritten;
        encoded.WriteStartArray();
        encoded.WriteEncodedRows("name,age\r\nAda,36\r\n"u8, includesHeader: true);
        bool headerPendingAfter = encoded.HeaderPending;
        bool rowWrittenAfter = encoded.RowWritten;
        WriteRecord(ref encoded, ("name", "Grace"), ("age", "45"));
        encoded.WriteEndArray();
        encoded.Flush();

        var publicBuffer = new ArrayBufferWriter<byte>();
        var plain = new Utf8DelimitedWriter(publicBuffer);
        plain.WriteStartArray();
        WriteRecord(ref plain, ("name", "Ada"), ("age", "36"));
        WriteRecord(ref plain, ("name", "Grace"), ("age", "45"));
        plain.WriteEndArray();
        plain.Flush();

        Assert.IsTrue(headerPendingBefore);
        Assert.IsFalse(rowWrittenBefore);
        Assert.IsFalse(headerPendingAfter);
        Assert.IsTrue(rowWrittenAfter);
        Assert.AreEqual(Encoding.UTF8.GetString(publicBuffer.WrittenSpan), Encoding.UTF8.GetString(encodedBuffer.WrittenSpan));
    }

    /// <summary>
    /// Verifies that a record encoded ahead without the header leaves the header pending, and marks a row written.
    /// </summary>
    [TestMethod]
    public void WriteEncodedRows_WhenTheRowsLeaveOutTheHeader_ShouldLeaveTheHeaderPending()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8DelimitedWriter(buffer);

        writer.WriteEncodedRows("1,2\r\n"u8, includesHeader: false);

        Assert.IsTrue(writer.HeaderPending);
        Assert.IsTrue(writer.RowWritten);
        Assert.AreEqual("1,2\r\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
    }
}
