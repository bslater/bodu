// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriterTests.WriteKeyUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Ini.Writer;

public partial class Utf8IniWriterTests
{
    /// <summary>
    /// Verifies that every short key and a long one, written from its UTF-8 bytes, is written exactly as
    /// <see cref="Utf8IniWriter.WritePropertyName(string)" /> writes it, to a buffer writer and to a stream.
    /// </summary>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteKeyUtf8_WhenNameIsAKey_ShouldWriteAsWritePropertyNameDoes(bool toStream)
    {
        var failures = new List<string>();
        foreach (string name in ShortNames().Where(Utf8IniWriter.IsKey).Append(new string('k', 400)))
        {
            byte[] utf8Name = Encoding.UTF8.GetBytes(name);
            byte[] actual = WriteWith((ref Utf8IniWriter writer) => writer.WriteKeyUtf8(utf8Name), toStream);
            byte[] expected = WriteWith((ref Utf8IniWriter writer) => writer.WritePropertyName(name), toStream);
            if (!actual.AsSpan().SequenceEqual(expected))
                failures.Add($"{Escape(name)}: {Convert.ToHexString(actual)}, expected {Convert.ToHexString(expected)}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
