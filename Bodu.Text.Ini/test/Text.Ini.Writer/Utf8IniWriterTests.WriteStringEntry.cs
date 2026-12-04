// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriterTests.WriteStringEntry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Ini.Writer;

public partial class Utf8IniWriterTests
{
    /// <summary>
    /// Verifies that an entry written from a key's UTF-8 bytes and a writable text value, every short one, text beyond
    /// ASCII with lone surrogates, and a long one, is exactly the entry
    /// <see cref="Utf8IniWriter.WritePropertyName(string)" /> and <see cref="Utf8IniWriter.WriteString(string)" /> write,
    /// to a buffer writer and to a stream.
    /// </summary>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteStringEntry_WhenValueIsWritable_ShouldWriteAsWritePropertyNameAndWriteStringDo(bool toStream)
    {
        string[] others = ["\u00E9t\u00E9", "a\uD800b", "\uDC00", "x\uD83D\uDE00y", "\uFEFF", new string('v', 5000)];
        var failures = new List<string>();
        foreach (string name in (string[])["k", new string('K', 300)])
        {
            byte[] utf8Name = Encoding.UTF8.GetBytes(name);
            foreach (string value in ShortNames().Where(Utf8IniWriter.IsWritableValue).Concat(others).Prepend(string.Empty))
            {
                byte[] actual = WriteWith((ref Utf8IniWriter writer) => writer.WriteStringEntry(utf8Name, value), toStream);
                byte[] expected = WriteWith(
                    (ref Utf8IniWriter writer) =>
                    {
                        writer.WritePropertyName(name);
                        writer.WriteString(value);
                    },
                    toStream);

                if (!actual.AsSpan().SequenceEqual(expected))
                    failures.Add($"{name.Length} {Escape(value)}: {Convert.ToHexString(actual)}, expected {Convert.ToHexString(expected)}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
