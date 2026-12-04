// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.WritePlainValue.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that a value that needs no quoting, written from its UTF-8 bytes, is written exactly as
    /// <see cref="Utf8DotEnvWriter.WriteString(string)" /> writes it, to a buffer writer and to a stream.
    /// </summary>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WritePlainValue_WhenValueNeedsNoQuoting_ShouldWriteAsWriteStringDoes(bool toStream)
    {
        foreach (string value in (string[])[string.Empty, "1", "-1.5E-05", "2026-02-03T04:05:06.1234567Z", new string('9', 500)])
        {
            byte[] utf8Value = Encoding.UTF8.GetBytes(value);

            byte[] actual = WriteWith((ref Utf8DotEnvWriter writer) => writer.WritePlainValue(utf8Value), export: false, toStream);
            byte[] expected = WriteWith((ref Utf8DotEnvWriter writer) => writer.WriteString(value), export: false, toStream);

            CollectionAssert.AreEqual(expected, actual, value);
        }
    }
}
