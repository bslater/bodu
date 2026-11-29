// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedRowEncoderTests.Clear.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Delimited.Writer;

public sealed partial class DelimitedRowEncoderTests
{
    /// <summary>
    /// Verifies that clearing the encoder drops what it holds, a row left unfinished included, so that the next record
    /// encodes from a first field, as each record does after the one before it was written or failed.
    /// </summary>
    [TestMethod]
    public void Clear_WhenARowIsUnfinished_ShouldDropItAndStartAfresh()
    {
        var encoder = new DelimitedRowEncoder(default);
        try
        {
            encoder.WriteField("partial", isOnly: false, rowWritten: true);
            encoder.Clear();
            int cleared = encoder.Written.Length;
            encoder.WriteField("a", isOnly: false, rowWritten: true);
            encoder.WriteField("b", isOnly: false, rowWritten: true);
            encoder.EndRow();

            Assert.AreEqual(0, cleared);
            Assert.AreEqual("a,b\r\n", Encoding.UTF8.GetString(encoder.Written));
        }
        finally
        {
            encoder.Dispose();
        }
    }
}
