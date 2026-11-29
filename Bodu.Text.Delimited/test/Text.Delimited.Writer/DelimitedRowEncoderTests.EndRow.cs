// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedRowEncoderTests.EndRow.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Delimited.Writer;

public sealed partial class DelimitedRowEncoderTests
{
    /// <summary>
    /// Verifies that ending a row writes the line break and starts the next row afresh, its first field written without a
    /// delimiter and tested as a first field, so that a header and a record encode as two rows.
    /// </summary>
    [TestMethod]
    public void EndRow_WhenAnotherRowFollows_ShouldStartItAsAFirstField()
    {
        var options = new DelimitedWriterOptions { CommentChar = '#' };
        var encoder = new DelimitedRowEncoder(options);
        try
        {
            encoder.WriteField("Name", isOnly: false, rowWritten: false);
            encoder.WriteField("Count", isOnly: false, rowWritten: false);
            encoder.EndRow();
            encoder.WriteField("#tag", isOnly: false, rowWritten: true);
            encoder.WriteField("#tag", isOnly: false, rowWritten: true);
            encoder.EndRow();

            Assert.AreEqual("Name,Count\r\n\"#tag\",#tag\r\n", Encoding.UTF8.GetString(encoder.Written));
        }
        finally
        {
            encoder.Dispose();
        }
    }
}
