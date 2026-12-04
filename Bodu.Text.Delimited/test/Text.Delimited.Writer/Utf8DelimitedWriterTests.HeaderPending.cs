// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DelimitedWriterTests.HeaderPending.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;

namespace Bodu.Text.Delimited.Writer;

public partial class Utf8DelimitedWriterTests
{
    /// <summary>
    /// Verifies that a header is pending until the first object record writes it, and never with
    /// <see cref="DelimitedWriterOptions.NoHeader" />.
    /// </summary>
    [TestMethod]
    public void HeaderPending_WhenRecordsAreWritten_ShouldBeTrueOnlyUntilTheHeaderIsWritten()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8DelimitedWriter(buffer);
        var headerless = new Utf8DelimitedWriter(new ArrayBufferWriter<byte>(), new DelimitedWriterOptions { NoHeader = true });

        bool before = writer.HeaderPending;
        writer.WriteStartArray();
        WriteRecord(ref writer, ("a", "1"));
        bool after = writer.HeaderPending;

        Assert.IsTrue(before);
        Assert.IsFalse(after);
        Assert.IsFalse(headerless.HeaderPending);
    }
}
