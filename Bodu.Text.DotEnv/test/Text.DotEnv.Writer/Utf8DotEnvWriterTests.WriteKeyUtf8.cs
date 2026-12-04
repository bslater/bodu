// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.WriteKeyUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that a key written from its UTF-8 bytes is written exactly as
    /// <see cref="Utf8DotEnvWriter.WritePropertyName(string)" /> writes it, with the <c>export</c> prefix or without it,
    /// to a buffer writer and to a stream.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void WriteKeyUtf8_WhenNameIsAKey_ShouldWriteAsWritePropertyNameDoes(bool export, bool toStream)
    {
        foreach (string name in (string[])["A", "_key_1", new string('K', 300)])
        {
            byte[] utf8Name = Encoding.UTF8.GetBytes(name);

            byte[] actual = WriteWith((ref Utf8DotEnvWriter writer) => writer.WriteKeyUtf8(utf8Name), export, toStream);
            byte[] expected = WriteWith((ref Utf8DotEnvWriter writer) => writer.WritePropertyName(name), export, toStream);

            CollectionAssert.AreEqual(expected, actual, name);
        }
    }
}
