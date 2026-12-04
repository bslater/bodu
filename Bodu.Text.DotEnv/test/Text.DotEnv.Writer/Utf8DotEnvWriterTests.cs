// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

using Bodu.Text.DotEnv.Reader;
using Bodu.Text.DotEnv.Writer;

namespace Bodu.Text.DotEnv.Writer;

/// <summary>
/// Contains tests for <see cref="Utf8DotEnvWriter" />, verifying the emitted bytes and round-trip fidelity against
/// <see cref="Utf8DotEnvReader" />.
/// </summary>
[TestClass]
public partial class Utf8DotEnvWriterTests
{
    /// <summary>The seed of the random values, fixed so that a failure reproduces.</summary>
    private const int Seed = 20261129;

    /// <summary>
    /// The characters the quoting rules treat specially, with plain characters, white space beyond ASCII, and lone
    /// surrogates among them.
    /// </summary>
    private static readonly char[] s_quotingAlphabet =
        [' ', '\t', '#', '"', '\'', '\\', '\n', '\r', 'a', '=', '$', (char)0xA0, (char)0x2028, (char)0x85, (char)0xD800, (char)0xDC00];

    /// <summary>
    /// An action on a writer that a test creates.
    /// </summary>
    /// <param name="writer">The writer.</param>
    private delegate void WriterAction(ref Utf8DotEnvWriter writer);

    /// <summary>
    /// Applies an action to a new writer, over a buffer writer or a stream, and returns the bytes it wrote.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="export"><see langword="true" /> to write the <c>export</c> prefix.</param>
    /// <param name="toStream"><see langword="true" /> to write to a stream; otherwise, to a buffer writer.</param>
    /// <returns>The bytes written.</returns>
    private static byte[] WriteWith(WriterAction action, bool export, bool toStream = false)
    {
        var options = new DotEnvWriterOptions { WriteExportPrefix = export };
        if (toStream)
        {
            using var stream = new MemoryStream();
            var streamWriter = new Utf8DotEnvWriter(stream, options);
            action(ref streamWriter);
            streamWriter.Flush();
            return stream.ToArray();
        }

        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8DotEnvWriter(buffer, options);
        action(ref writer);
        writer.Flush();
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Creates every value of up to the given length over <see cref="s_quotingAlphabet" />.
    /// </summary>
    /// <param name="maxLength">The greatest length.</param>
    /// <returns>The values.</returns>
    private static List<string> CreateShortValues(int maxLength)
    {
        var values = new List<string> { string.Empty };
        var current = new List<string> { string.Empty };
        for (int length = 1; length <= maxLength; length++)
        {
            var next = new List<string>(current.Count * s_quotingAlphabet.Length);
            foreach (string prefix in current)
            {
                foreach (char c in s_quotingAlphabet)
                    next.Add(prefix + c);
            }

            values.AddRange(next);
            current = next;
        }

        return values;
    }

    /// <summary>
    /// Creates seeded random values of up to sixty-four characters, mostly plain characters with the special ones of
    /// <see cref="s_quotingAlphabet" /> among them, long enough for the vectorized searches.
    /// </summary>
    /// <param name="count">The number of values.</param>
    /// <returns>The values.</returns>
    private static List<string> CreateRandomValues(int count)
    {
        var random = new Random(Seed);
        var values = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            char[] chars = new char[random.Next(65)];
            for (int j = 0; j < chars.Length; j++)
            {
                chars[j] = random.Next(12) switch
                {
                    0 => s_quotingAlphabet[random.Next(s_quotingAlphabet.Length)],
                    1 => (char)random.Next(0x80, 0x10000),
                    _ => (char)random.Next(0x21, 0x7F),
                };
            }

            values.Add(new string(chars));
        }

        return values;
    }

    /// <summary>
    /// Writes the supplied entries to a buffer and returns the emitted text.
    /// </summary>
    /// <param name="entries">The key/value entries to write.</param>
    /// <returns>The emitted DotEnv text.</returns>
    private static string Write(params (string Key, string Value)[] entries)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8DotEnvWriter(buffer);

        writer.WriteStartObject();
        foreach ((string key, string value) in entries)
        {
            writer.WritePropertyName(key);
            writer.WriteString(value);
        }

        writer.WriteEndObject();
        writer.Flush();

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Verifies that a simple entry is written unquoted as a <c>KEY=VALUE</c> line.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenSimpleValue_ShouldWriteUnquotedLine()
    {
        string text = Write(("HOST", "localhost"));

        Assert.AreEqual("HOST=localhost\n", text);
    }

    /// <summary>
    /// Verifies that a value containing whitespace and a hash is double-quoted and escaped.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenValueNeedsQuoting_ShouldDoubleQuoteAndEscape()
    {
        string text = Write(("MSG", "a\tb\nc"));

        Assert.AreEqual("MSG=\"a\\tb\\nc\"\n", text);
    }

    /// <summary>
    /// Verifies that an empty value is written as a bare assignment.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenEmptyValue_ShouldWriteBareAssignment()
    {
        string text = Write(("EMPTY", string.Empty));

        Assert.AreEqual("EMPTY=\n", text);
    }

    /// <summary>
    /// Verifies that a document written by <see cref="Utf8DotEnvWriter" /> reads back to the same key/value pairs
    /// through <see cref="Utf8DotEnvReader" />.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenRoundTripped_ShouldPreserveKeyValuePairs()
    {
        (string Key, string Value)[] entries =
        [
            ("HOST", "localhost"),
            ("MSG", "hello world # not a comment"),
            ("MULTILINE", "line1\nline2"),
            ("EMPTY", string.Empty),
        ];

        string text = Write(entries);
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        var reader = new Utf8DotEnvReader(bytes);

        var readBack = new List<(string Key, string Value)>();
        string? pendingKey = null;

        while (reader.Read())
        {
            if (reader.TokenType == DotEnvTokenType.PropertyName)
                pendingKey = reader.GetString();
            else if (reader.TokenType == DotEnvTokenType.String)
                readBack.Add((pendingKey!, reader.GetString()));
        }

        CollectionAssert.AreEqual(entries, readBack);
    }
}
