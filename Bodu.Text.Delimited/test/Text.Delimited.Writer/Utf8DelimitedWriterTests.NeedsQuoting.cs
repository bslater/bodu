// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DelimitedWriterTests.NeedsQuoting.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Delimited.Writer;

public partial class Utf8DelimitedWriterTests
{
    /// <summary>
    /// Dialects that move the delimiter, the quote and the comment character onto characters the default dialect leaves
    /// plain.
    /// </summary>
    private static readonly DelimitedWriterOptions[] s_quotingDialects =
    [
        default,
        new() { Delimiter = ';', Quote = '\'' },
        new() { Delimiter = '\t', CommentChar = '!' },
        new() { Delimiter = '|', Quote = '~', CommentChar = '1' },
    ];

    /// <summary>
    /// Verifies that, in every dialect, for every position in a row and before and after the first row, each field of up
    /// to three characters over the characters that matter to some dialect needs quoting exactly when the replaced rules
    /// say it does.
    /// </summary>
    [TestMethod]
    public void NeedsQuoting_WhenFieldIsText_ShouldAgreeWithTheReplacedRules()
    {
        var failures = new List<string>();
        foreach (string field in DelimitedRowEncoderTests.CreateShortFields(3))
        {
            foreach (DelimitedWriterOptions options in s_quotingDialects)
            {
                foreach ((bool isFirst, bool isOnly, bool rowWritten) in Positions())
                {
                    bool expected = DelimitedQuotingReference.NeedsQuoting(field, isFirst, isOnly, rowWritten, options);
                    if (Utf8DelimitedWriter.NeedsQuoting(field, isFirst, isOnly, rowWritten, options) != expected)
                        failures.Add($"{Convert.ToHexString(Encoding.UTF8.GetBytes(field))} {isFirst} {isOnly} {rowWritten} delimiter {options.EffectiveDelimiter}: expected {expected}");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that, in every dialect, for every position in a row, each ASCII field of up to two characters needs
    /// quoting from its bytes exactly when it does from its text.
    /// </summary>
    [TestMethod]
    public void NeedsQuoting_WhenFieldIsAscii_ShouldAgreeWithTheTextOverload()
    {
        var fields = new List<string> { string.Empty };
        for (int first = 0; first < 0x80; first++)
        {
            fields.Add(((char)first).ToString());
            for (int second = 0; second < 0x80; second++)
                fields.Add(string.Concat((char)first, (char)second));
        }

        var failures = new List<string>();
        foreach (string field in fields)
        {
            byte[] ascii = Encoding.ASCII.GetBytes(field);
            foreach (DelimitedWriterOptions options in s_quotingDialects)
            {
                foreach ((bool isFirst, bool isOnly, bool rowWritten) in Positions())
                {
                    bool expected = Utf8DelimitedWriter.NeedsQuoting(field, isFirst, isOnly, rowWritten, options);
                    if (Utf8DelimitedWriter.NeedsQuoting(ascii, isFirst, isOnly, options) != expected)
                        failures.Add($"{Convert.ToHexString(ascii)} {isFirst} {isOnly} {rowWritten} delimiter {options.EffectiveDelimiter}: expected {expected}");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Enumerates the positions a field can hold: first or not, alone or not, before or after the first row.
    /// </summary>
    /// <returns>The positions.</returns>
    private static IEnumerable<(bool IsFirst, bool IsOnly, bool RowWritten)> Positions()
    {
        foreach (bool rowWritten in (bool[])[false, true])
        {
            yield return (true, true, rowWritten);
            yield return (true, false, rowWritten);
            yield return (false, false, rowWritten);
        }
    }
}
