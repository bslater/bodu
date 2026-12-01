// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.WriteAsciiEntry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that an entry of a plain ASCII value, every one among the values the plain ASCII tests try and a long
    /// one, is exactly the entry <see cref="Utf8DotEnvWriter.WriteStringEntry(ReadOnlySpan{byte}, string)" /> writes, and
    /// the one <see cref="Utf8DotEnvWriter.WritePropertyName(string)" /> and
    /// <see cref="Utf8DotEnvWriter.WriteString(string)" /> write, for a short key and a long one, with the <c>export</c>
    /// prefix and without it, to a buffer writer and to a stream.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void WriteAsciiEntry_WhenValueIsPlainAscii_ShouldWriteAsWriteStringEntryDoes(bool export, bool toStream)
    {
        var failures = new List<string>();
        foreach (string name in (string[])["A", new string('K', 200)])
        {
            byte[] utf8Name = Encoding.UTF8.GetBytes(name);
            foreach (string value in PlainAsciiValues())
            {
                byte[] actual = WriteWith((ref Utf8DotEnvWriter writer) => writer.WriteAsciiEntry(utf8Name, value), export, toStream);
                byte[] expected = WriteWith((ref Utf8DotEnvWriter writer) => writer.WriteStringEntry(utf8Name, value), export, toStream);
                byte[] written = WriteWith(
                    (ref Utf8DotEnvWriter writer) =>
                    {
                        writer.WritePropertyName(name);
                        writer.WriteString(value);
                    },
                    export,
                    toStream);

                if (!actual.AsSpan().SequenceEqual(expected) || !actual.AsSpan().SequenceEqual(written))
                    failures.Add($"{name.Length} {Convert.ToHexString(Encoding.UTF8.GetBytes(value))}: {Convert.ToHexString(actual)}, expected {Convert.ToHexString(expected)}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that an entry of a plain ASCII value asks a caller's buffer writer for a buffer, and advances it, exactly
    /// as <see cref="Utf8DotEnvWriter.WriteStringEntry(ReadOnlySpan{byte}, string)" /> does, after other entries, with
    /// the <c>export</c> prefix and without it.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WriteAsciiEntry_WhenWritingToABufferWriter_ShouldAskForWhatWriteStringEntryAsksFor(bool export)
    {
        var options = new DotEnvWriterOptions { WriteExportPrefix = export };
        byte[] utf8Name = "KEY"u8.ToArray();
        var failures = new List<string>();
        foreach (string value in PlainAsciiValues())
        {
            var actual = new RecordingBufferWriter();
            var writer = new Utf8DotEnvWriter(actual, options);
            writer.WritePlainEntry(utf8Name, "1"u8);
            writer.WriteAsciiEntry(utf8Name, value);
            writer.Flush();

            var expected = new RecordingBufferWriter();
            writer = new Utf8DotEnvWriter(expected, options);
            writer.WritePlainEntry(utf8Name, "1"u8);
            writer.WriteStringEntry(utf8Name, value);
            writer.Flush();

            if (!actual.Calls.SequenceEqual(expected.Calls) || !actual.WrittenSpan.SequenceEqual(expected.WrittenSpan))
                failures.Add($"{Convert.ToHexString(Encoding.UTF8.GetBytes(value))}: {string.Join(", ", actual.Calls)}, expected {string.Join(", ", expected.Calls)}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Gets the plain ASCII values among the values the plain ASCII tests try, with a long one.
    /// </summary>
    /// <returns>The values.</returns>
    private static IEnumerable<string> PlainAsciiValues() =>
        CandidateValues().Where(Utf8DotEnvWriter.IsPlainAscii).Append(new string('v', 5000));
}
