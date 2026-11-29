// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8IniReaderTests.RawSpan.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Ini.Reader;

public partial class Utf8IniReaderTests
{
    /// <summary>
    /// Verifies that the reader made to return ranges reads each edge and seeded random document as the reader that
    /// returns strings does: the same tokens, lines, offsets and exceptions, each range a slice of the input at its
    /// offset that decodes to the string the other reader returns, with the comments, which it skips, left out.
    /// </summary>
    /// <param name="skipComments">
    /// <see langword="true" /> for the string reader to skip comments; otherwise, it returns them, and they are left out
    /// of the comparison.
    /// </param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RawSpan_WhenDocumentIsRead_ShouldDecodeToWhatTheStringReaderReturns(bool skipComments)
    {
        var failures = new List<string>();
        foreach (byte[] document in IniEntryTableTests.EdgeDocuments.Concat(IniEntryTableTests.CreateRandomDocuments(300)))
        {
            string expected = DescribeStrings(document, new IniReaderOptions { SkipComments = skipComments });
            string actual = DescribeRanges(document);
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                failures.Add($"{Convert.ToHexString(document)}: {actual}, expected {expected}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Describes the tokens the string reader returns, comments left out, or the exception it throws.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The reader options.</param>
    /// <returns>The description.</returns>
    private static string DescribeStrings(byte[] document, IniReaderOptions options)
    {
        var text = new StringBuilder();
        try
        {
            var reader = new Utf8IniReader(document, options);
            while (reader.Read())
            {
                if (reader.TokenType == IniTokenType.Comment)
                    continue;

                text.Append(CultureInfo.InvariantCulture, $"{reader.TokenType} {reader.LineNumber} {reader.TokenStartIndex} {reader.GetString()}|");
            }
        }
        catch (IniFormatException ex)
        {
            text.Append(CultureInfo.InvariantCulture, $"{ex.Message} {ex.LineNumber} {ex.Offset}");
        }

        return text.ToString();
    }

    /// <summary>
    /// Describes the tokens the range reader returns, each range decoded, or the exception it throws, and checks that each
    /// range is the slice of the input at its offset.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The description.</returns>
    private static string DescribeRanges(byte[] document)
    {
        var text = new StringBuilder();
        try
        {
            var reader = new Utf8IniReader(document, IniReaderOptions.Default, raw: true);
            while (reader.Read())
            {
                if (!reader.RawSpan.SequenceEqual(document.AsSpan(reader.RawStart, reader.RawSpan.Length)))
                    return "a range is not the slice of the input at its offset";

                text.Append(CultureInfo.InvariantCulture, $"{reader.TokenType} {reader.LineNumber} {reader.TokenStartIndex} {Encoding.UTF8.GetString(reader.RawSpan)}|");
            }
        }
        catch (IniFormatException ex)
        {
            text.Append(CultureInfo.InvariantCulture, $"{ex.Message} {ex.LineNumber} {ex.Offset}");
        }

        return text.ToString();
    }
}
