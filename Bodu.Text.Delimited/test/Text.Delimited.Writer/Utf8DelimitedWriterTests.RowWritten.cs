// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DelimitedWriterTests.RowWritten.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Delimited.Writer;

public partial class Utf8DelimitedWriterTests
{
    /// <summary>
    /// Verifies that no row is written until the first record, and that a writer continuing a document starts with one
    /// written, so that a field that begins with U+FEFF is quoted only at the start of a document.
    /// </summary>
    [TestMethod]
    public void RowWritten_WhenRecordsAreWritten_ShouldBeTrueFromTheFirstRow()
    {
        var writer = new Utf8DelimitedWriter(new ArrayBufferWriter<byte>(), new DelimitedWriterOptions { NoHeader = true });
        var continuing = new Utf8DelimitedWriter(new ArrayBufferWriter<byte>(), default, continuesDocument: true);

        bool before = writer.RowWritten;
        writer.WriteStartArray();
        writer.WriteStartArray();
        writer.WriteString("x");
        writer.WriteEndArray();
        bool after = writer.RowWritten;

        Assert.IsFalse(before);
        Assert.IsTrue(after);
        Assert.IsTrue(continuing.RowWritten);
    }
}
