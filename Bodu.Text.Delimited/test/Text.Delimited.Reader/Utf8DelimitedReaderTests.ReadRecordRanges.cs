// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DelimitedReaderTests.ReadRecordRanges.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

using Bodu.Test.Kat;

namespace Bodu.Text.Delimited.Reader;

public partial class Utf8DelimitedReaderTests
{
    /// <summary>
    /// The dialects and policies the range reading is held to the token reading under.
    /// </summary>
    private static readonly DelimitedReaderOptions[] s_rangeOptions =
    [
        default,
        new() { NoHeader = true },
        new() { TrimFields = true, AllowComments = true },
        new() { FieldCountBehavior = DelimitedFieldCountBehavior.Ragged, DuplicateHeaderBehavior = DelimitedDuplicateHeaderBehavior.TakeFirst },
        new() { MalformedRecordBehavior = DelimitedMalformedRecordBehavior.SkipRecord, DuplicateHeaderBehavior = DelimitedDuplicateHeaderBehavior.TakeLast },
        new() { Delimiter = ';', Quote = '\'', CommentChar = '!', AllowComments = true },
        new() { Delimiter = '\t', NoHeader = true, TrimFields = true },
    ];

    /// <summary>
    /// Verifies that, under every dialect and policy, reading the corpus documents and seeded random documents as ranges
    /// gives the headers and the records, each field decoded from its range, that reading them as tokens gives, or the
    /// same exception, message, line and offset included.
    /// </summary>
    [TestMethod]
    public void ReadRecordRanges_WhenDocumentIsRead_ShouldGiveTheRecordsTheTokensGive()
    {
        List<string> failures = CheckRangeReading(CreateRangeDocuments(600));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that many more seeded random documents read as ranges give what they give read as tokens.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void ReadRecordRanges_WhenDocumentIsRandom_ForAWideSweep_ShouldGiveTheRecordsTheTokensGive()
    {
        List<string> failures = CheckRangeReading(CreateRangeDocuments(20_000));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that decoding an escaped field run by run between its quotes gives the text decoding it whole and then
    /// collapsing its doubled quotes gives, around bytes that are not valid UTF-8 included.
    /// </summary>
    [TestMethod]
    public void DecodeEscapedQuotes_WhenTheFieldHoldsInvalidUtf8_ShouldDecodeAsTheWholeFieldDecodes()
    {
        byte[][] fields =
        [
            "a\"\"b"u8.ToArray(), [0xE2, 0x80, 0x22, 0x22, 0xA8], [0x22, 0x22, 0xFF], [0xC3, 0x22, 0x22, 0xA9], [0xF0, 0x9F, 0x22, 0x22],
            "\"\"\"\""u8.ToArray(), [],
        ];

        foreach (byte[] field in fields)
        {
            char[] destination = new char[field.Length];
            int written = Utf8DelimitedReader.DecodeEscapedQuotes(field, (byte)'"', destination);

            string expected = Encoding.UTF8.GetString(field).Replace("\"\"", "\"", StringComparison.Ordinal);
            Assert.AreEqual(expected, new string(destination, 0, written), Convert.ToHexString(field));
        }
    }

    /// <summary>
    /// Checks each document under every dialect and policy, reading it as ranges against reading it as tokens.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckRangeReading(IEnumerable<byte[]> documents)
    {
        var failures = new List<string>();
        foreach (byte[] document in documents)
        {
            foreach (DelimitedReaderOptions options in s_rangeOptions)
            {
                string expected = DescribeTokenRecords(document, options);
                string actual = DescribeRangeRecords(document, options);
                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                    failures.Add($"{Convert.ToHexString(document)} delimiter {options.EffectiveDelimiter} header {!options.NoHeader}: {actual}, expected {expected}");
            }
        }

        return failures;
    }

    /// <summary>
    /// Describes the headers and records reading a document as tokens gives, as the serializer collected them before it
    /// read ranges, or the exception the reading throws.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The dialect and policies.</param>
    /// <returns>The description.</returns>
    private static string DescribeTokenRecords(byte[] document, DelimitedReaderOptions options)
    {
        var text = new StringBuilder();
        try
        {
            var reader = new Utf8DelimitedReader(document, options);
            var row = new List<string>();
            bool inRow = false;
            int depth = 0;
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case DelimitedTokenType.StartArray:
                    case DelimitedTokenType.StartObject:
                        if (++depth == 2)
                        {
                            row.Clear();
                            inRow = true;
                        }

                        break;

                    case DelimitedTokenType.EndArray:
                    case DelimitedTokenType.EndObject:
                        if (depth == 2 && inRow)
                        {
                            AppendRecord(text, row);
                            inRow = false;
                        }

                        depth--;
                        break;

                    case DelimitedTokenType.String:
                        if (inRow)
                            row.Add(reader.GetString());

                        break;

                    default:
                        break;
                }
            }

            text.Append("headers ").Append(string.Join('|', reader.Headers));
        }
        catch (DelimitedFormatException ex)
        {
            text.Append(CultureInfo.InvariantCulture, $"{ex.Message} {ex.LineNumber} {ex.Offset}");
        }

        return text.ToString();
    }

    /// <summary>
    /// Describes the headers and records reading a document as ranges gives, each field decoded from its range, or the
    /// exception the reading throws.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The dialect and policies.</param>
    /// <returns>The description.</returns>
    private static string DescribeRangeRecords(byte[] document, DelimitedReaderOptions options)
    {
        var text = new StringBuilder();
        try
        {
            var reader = new Utf8DelimitedReader(document, options);
            reader.StartRangeReading();
            var row = new List<string>();
            while (reader.ReadRecordRanges())
            {
                row.Clear();
                ReadOnlySpan<(int Start, int Length)> ranges = reader.RecordRanges;
                for (int field = 0; field < ranges.Length; field++)
                {
                    ReadOnlySpan<byte> raw = document.AsSpan(ranges[field].Start, ranges[field].Length);
                    if (reader.EscapedFields?.Contains(field) == true)
                    {
                        char[] decoded = new char[raw.Length];
                        row.Add(new string(decoded, 0, Utf8DelimitedReader.DecodeEscapedQuotes(raw, (byte)options.EffectiveQuote, decoded)));
                    }
                    else
                    {
                        row.Add(Encoding.UTF8.GetString(raw));
                    }
                }

                AppendRecord(text, row);
            }

            text.Append("headers ").Append(string.Join('|', reader.Headers));
        }
        catch (DelimitedFormatException ex)
        {
            text.Append(CultureInfo.InvariantCulture, $"{ex.Message} {ex.LineNumber} {ex.Offset}");
        }

        return text.ToString();
    }

    /// <summary>
    /// Appends a record's fields to a description.
    /// </summary>
    /// <param name="text">The description.</param>
    /// <param name="row">The fields.</param>
    private static void AppendRecord(StringBuilder text, List<string> row) =>
        text.Append('[').AppendJoin('|', row).Append("] ");

    /// <summary>
    /// Creates the documents the range reading is checked over: the corpus documents and seeded random ones whose fields
    /// hold delimiters, quotes, doubled quotes, line breaks, white space, comment characters, a byte order mark, text
    /// beyond ASCII and bytes that are not valid UTF-8, and whose quoting is sometimes malformed.
    /// </summary>
    /// <param name="randomCount">The number of random documents.</param>
    /// <returns>The documents.</returns>
    private static List<byte[]> CreateRangeDocuments(int randomCount)
    {
        var documents = Rfc4180CorpusData.Select(static row => Encoding.UTF8.GetBytes(((ValidKat<string, string[][]>)row[0]).Input)).ToList();
        string[] pieces = ["a", "b", "1", " ", "\t", ",", ";", "\"", "'", "\"\"", "''", "#", "!", "\r", "\n", "\r\n", "\u00E9", "\uFEFF", "x y"];
        var random = new Random(20261129);
        for (int d = 0; d < randomCount; d++)
        {
            var bytes = new List<byte>();
            int records = random.Next(0, 6);
            for (int r = 0; r < records; r++)
            {
                int fields = random.Next(1, 5);
                for (int f = 0; f < fields; f++)
                {
                    if (f > 0)
                        bytes.Add((byte)(random.Next(3) == 0 ? ';' : random.Next(5) == 0 ? '\t' : ','));

                    bool quoted = random.Next(3) == 0;
                    char quote = random.Next(4) == 0 ? '\'' : '"';
                    if (quoted)
                        bytes.Add((byte)quote);

                    int length = random.Next(0, 5);
                    for (int p = 0; p < length; p++)
                        bytes.AddRange(Encoding.UTF8.GetBytes(pieces[random.Next(pieces.Length)]));

                    if (random.Next(30) == 0)
                        bytes.Add((byte)(0x80 + random.Next(0x80)));

                    if (quoted && random.Next(8) != 0)
                        bytes.Add((byte)quote);
                }

                bytes.AddRange(random.Next(3) == 0 ? "\r\n"u8.ToArray() : "\n"u8.ToArray());
            }

            documents.Add([.. bytes]);
        }

        return documents;
    }
}
