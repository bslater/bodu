// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniWriterTests.WritePlainEntry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.Ini.Writer;

public partial class Utf8IniWriterTests
{
    /// <summary>
    /// Verifies that, for every value of every scalar type that the typed codecs write as UTF-8 rather than as text, the
    /// text is a writable value and the entry written from its bytes is exactly the entry
    /// <see cref="Utf8IniWriter.WritePropertyName(string)" /> and <see cref="Utf8IniWriter.WriteString(string)" /> write.
    /// </summary>
    [TestMethod]
    public void WritePlainEntry_WhenValueIsWhatACodecWritesAsUtf8_ShouldWriteAsTheTextIsWritten()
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
                if (!Utf8IniWriter.IsWritableValue(text))
                {
                    failures.Add($"{type} {Escape(text)}: not writable");
                    continue;
                }

                byte[] utf8Value = Encoding.UTF8.GetBytes(text);
                byte[] actual = WriteWith((ref Utf8IniWriter writer) => writer.WritePlainEntry("key"u8, utf8Value));
                byte[] expected = WriteWith(
                    (ref Utf8IniWriter writer) =>
                    {
                        writer.WritePropertyName("key");
                        writer.WriteString(text);
                    });

                if (!actual.AsSpan().SequenceEqual(expected))
                    failures.Add($"{type} {Escape(text)}: {Encoding.UTF8.GetString(actual)}, expected {Encoding.UTF8.GetString(expected)}");
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }
}
