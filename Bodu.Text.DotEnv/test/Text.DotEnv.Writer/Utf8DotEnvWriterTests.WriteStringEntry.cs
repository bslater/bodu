// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.WriteStringEntry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that an entry written from a key's UTF-8 bytes and a text value is exactly the entry
    /// <see cref="Utf8DotEnvWriter.WritePropertyName(string)" /> and <see cref="Utf8DotEnvWriter.WriteString(string)" />
    /// write, for every short value over the quoting alphabet and seeded random values, with the <c>export</c> prefix or
    /// without it, to a buffer writer and to a stream.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void WriteStringEntry_WhenValueIsAnyText_ShouldWriteAsWritePropertyNameAndWriteStringDo(bool export, bool toStream)
    {
        var failures = new List<string>();
        foreach (string name in (string[])["A", new string('K', 200)])
        {
            byte[] utf8Name = Encoding.UTF8.GetBytes(name);
            foreach (string value in (List<string>)[.. CreateShortValues(2), .. CreateRandomValues(300), new string('v', 5000)])
            {
                byte[] actual = WriteWith((ref Utf8DotEnvWriter writer) => writer.WriteStringEntry(utf8Name, value), export, toStream);
                byte[] expected = WriteWith(
                    (ref Utf8DotEnvWriter writer) =>
                    {
                        writer.WritePropertyName(name);
                        writer.WriteString(value);
                    },
                    export,
                    toStream);

                if (!actual.AsSpan().SequenceEqual(expected))
                    failures.Add($"{name.Length} {Convert.ToHexString(Encoding.UTF8.GetBytes(value))}: {Convert.ToHexString(actual)}, expected {Convert.ToHexString(expected)}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
