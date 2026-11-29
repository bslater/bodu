// ---------------------------------------------------------------------------------------------------------------
// <copyright file="DelimitedRowEncoderTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Delimited.Writer;

/// <summary>
/// Provides tests for <see cref="DelimitedRowEncoder" />, which encodes a record's rows before the serializer writes them,
/// held to the rows the writer wrote field by field under the replaced rules of <see cref="DelimitedQuotingReference" />.
/// </summary>
[TestClass]
public sealed partial class DelimitedRowEncoderTests
{
    /// <summary>The seed of the random fields, fixed so that a failure reproduces.</summary>
    private const int Seed = 20261129;

    /// <summary>
    /// Dialects that move the delimiter, the quote and the comment character onto characters the default dialect leaves
    /// plain.
    /// </summary>
    private static readonly DelimitedWriterOptions[] s_dialects =
    [
        default,
        new() { Delimiter = ';', Quote = '\'' },
        new() { Delimiter = '\t' },
        new() { Delimiter = '|', Quote = '~', CommentChar = '!' },
        new() { Delimiter = '.', Quote = '-', CommentChar = '1' },
    ];

    /// <summary>
    /// The characters that matter to some dialect, with plain characters, white space, the byte order mark, characters
    /// beyond ASCII and lone surrogates among them.
    /// </summary>
    private static readonly char[] s_fieldAlphabet =
        [',', ';', '\t', '|', '.', '"', '\'', '~', '-', '#', '!', '1', ' ', '\r', '\n', 'a', '\uFEFF', '\u00E9', '\uD800', '\uDC00'];

    /// <summary>
    /// Creates every field of up to the given length over <see cref="s_fieldAlphabet" />.
    /// </summary>
    /// <param name="maxLength">The greatest length.</param>
    /// <returns>The fields.</returns>
    internal static List<string> CreateShortFields(int maxLength)
    {
        var fields = new List<string> { string.Empty };
        var current = new List<string> { string.Empty };
        for (int length = 1; length <= maxLength; length++)
        {
            var next = new List<string>(current.Count * s_fieldAlphabet.Length);
            foreach (string prefix in current)
            {
                foreach (char c in s_fieldAlphabet)
                    next.Add(prefix + c);
            }

            fields.AddRange(next);
            current = next;
        }

        return fields;
    }

    /// <summary>
    /// Creates seeded random rows of one to five fields of up to forty characters, mostly plain characters with those of
    /// <see cref="s_fieldAlphabet" /> among them.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    /// <returns>The rows.</returns>
    internal static List<string[]> CreateRandomRows(int count)
    {
        var random = new Random(Seed);
        var rows = new List<string[]>(count);
        for (int r = 0; r < count; r++)
        {
            string[] row = new string[random.Next(1, 6)];
            for (int f = 0; f < row.Length; f++)
            {
                char[] chars = new char[random.Next(random.Next(4) == 0 ? 0 : 41)];
                for (int c = 0; c < chars.Length; c++)
                {
                    chars[c] = random.Next(6) switch
                    {
                        0 => s_fieldAlphabet[random.Next(s_fieldAlphabet.Length)],
                        1 => (char)random.Next(0x80, 0x10000),
                        _ => (char)random.Next(0x20, 0x7F),
                    };
                }

                row[f] = new string(chars);
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>
    /// Encodes a row of text fields and returns the bytes the encoder holds.
    /// </summary>
    /// <param name="fields">The fields.</param>
    /// <param name="options">The dialect.</param>
    /// <param name="rowWritten"><see langword="true" /> if a row has already been written to the document.</param>
    /// <returns>The row's bytes.</returns>
    private static byte[] EncodeRow(IReadOnlyList<string> fields, DelimitedWriterOptions options, bool rowWritten)
    {
        var encoder = new DelimitedRowEncoder(options);
        try
        {
            foreach (string field in fields)
                encoder.WriteField(field, isOnly: fields.Count == 1, rowWritten);

            encoder.EndRow();
            return encoder.Written.ToArray();
        }
        finally
        {
            encoder.Dispose();
        }
    }
}
