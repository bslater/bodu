// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.WritePlainEntry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that, for every value of every scalar type that the typed codecs write as UTF-8 rather than as text, the
    /// entry written from the bytes is exactly the entry <see cref="Utf8DotEnvWriter.WritePropertyName(string)" /> and
    /// <see cref="Utf8DotEnvWriter.WriteString(string)" /> write for the string codec's text, which therefore never needs
    /// quoting, with the <c>export</c> prefix or without it.
    /// </summary>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WritePlainEntry_WhenValueIsWhatACodecWritesAsUtf8_ShouldWriteAsTheTextIsWritten(bool export)
    {
        var failures = new List<string>();
        foreach (Type type in FlatScalarCodecsTests.ScalarTypes)
        {
            FlatScalarKind kind = InvariantScalarCodec.Classify(type);
            if (kind is FlatScalarKind.String or FlatScalarKind.Char or FlatScalarKind.Enum or FlatScalarKind.Uri)
                continue;

            foreach (object? value in FlatScalarCodecsTests.CreateValues(type, 50))
            {
                string text = InvariantScalarCodec.Format(value, kind, InvariantScalarCodec.Policy.Configuration);
                byte[] utf8Value = Encoding.UTF8.GetBytes(text);

                byte[] actual = WriteWith((ref Utf8DotEnvWriter writer) => writer.WritePlainEntry("KEY"u8, utf8Value), export);
                byte[] expected = WriteWith(
                    (ref Utf8DotEnvWriter writer) =>
                    {
                        writer.WritePropertyName("KEY");
                        writer.WriteString(text);
                    },
                    export);

                if (!actual.AsSpan().SequenceEqual(expected))
                    failures.Add($"{type} {text}: {Encoding.UTF8.GetString(actual)}, expected {Encoding.UTF8.GetString(expected)}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
