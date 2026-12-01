// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriterTests.WriteAsciiEntry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.Ini.Writer;

public partial class Utf8IniWriterTests
{
    /// <summary>
    /// Verifies that an entry of a plain ASCII value, every one among the placed characters and the short values and a
    /// long one, is exactly the entry <see cref="Utf8IniWriter.WriteStringEntry(ReadOnlySpan{byte}, string)" /> writes,
    /// for a short key and a long one, to a buffer writer and to a stream.
    /// </summary>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteAsciiEntry_WhenValueIsPlainAscii_ShouldWriteAsWriteStringEntryDoes(bool toStream)
    {
        var failures = new List<string>();
        foreach (string name in (string[])["k", new string('K', 300)])
        {
            byte[] utf8Name = Encoding.UTF8.GetBytes(name);
            foreach (string value in PlainAsciiValues())
            {
                byte[] actual = WriteWith((ref Utf8IniWriter writer) => writer.WriteAsciiEntry(utf8Name, value), toStream);
                byte[] expected = WriteWith((ref Utf8IniWriter writer) => writer.WriteStringEntry(utf8Name, value), toStream);

                if (!actual.AsSpan().SequenceEqual(expected))
                    failures.Add($"{name.Length} {Escape(value)}: {Convert.ToHexString(actual)}, expected {Convert.ToHexString(expected)}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that an entry of a plain ASCII value asks a caller's buffer writer for a buffer, and advances it, exactly
    /// as <see cref="Utf8IniWriter.WriteStringEntry(ReadOnlySpan{byte}, string)" /> does, after other entries.
    /// </summary>
    [TestMethod]
    public void WriteAsciiEntry_WhenWritingToABufferWriter_ShouldAskForWhatWriteStringEntryAsksFor()
    {
        byte[] utf8Name = "key"u8.ToArray();
        var failures = new List<string>();
        foreach (string value in PlainAsciiValues())
        {
            var actual = new RecordingBufferWriter();
            var writer = new Utf8IniWriter(actual);
            writer.WritePlainEntry(utf8Name, "1"u8);
            writer.WriteAsciiEntry(utf8Name, value);
            writer.Flush();

            var expected = new RecordingBufferWriter();
            writer = new Utf8IniWriter(expected);
            writer.WritePlainEntry(utf8Name, "1"u8);
            writer.WriteStringEntry(utf8Name, value);
            writer.Flush();

            if (!actual.Calls.SequenceEqual(expected.Calls) || !actual.WrittenSpan.SequenceEqual(expected.WrittenSpan))
                failures.Add($"{Escape(value)}: {string.Join(", ", actual.Calls)}, expected {string.Join(", ", expected.Calls)}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Gets the plain ASCII values among the placed characters and the short values, with a long one.
    /// </summary>
    /// <returns>The values.</returns>
    private static IEnumerable<string> PlainAsciiValues() =>
        PlacedCharacterTexts.Create().Concat(ShortNames()).Where(Utf8IniWriter.IsPlainAscii).Append(new string('v', 5000));
}
