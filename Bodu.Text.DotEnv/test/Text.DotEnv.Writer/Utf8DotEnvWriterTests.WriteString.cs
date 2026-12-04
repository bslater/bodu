// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.WriteString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.DotEnv.Reader;

namespace Bodu.Text.DotEnv.Writer;

/// <summary>
/// Contains the <see cref="Utf8DotEnvWriter.WriteString(string)" /> tests that hold the writer's quoting to what the
/// reader trims and treats as an inline comment.
/// </summary>
public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that a value whose whitespace the reader would trim from an end, or would read as starting an inline
    /// comment, is written double-quoted and reads back unchanged, for whitespace other than space and tab.
    /// </summary>
    /// <param name="testName">The human-readable scenario label.</param>
    /// <param name="value">The value to write.</param>
    [TestMethod]
    [DataRow("a form feed first", "\fvalue")]
    [DataRow("a vertical tab last", "value\v")]
    [DataRow("a no-break space first", " value")]
    [DataRow("an ideographic space last", "value　")]
    [DataRow("a no-break space before a hash", "a #b")]
    public void WriteString_WhenWhitespaceWouldBeTrimmedOrStartAComment_ShouldQuoteTheValueSoItReadsBack(string testName, string value)
    {
        _ = testName;

        string text = Write(("KEY", value));

        var reader = new Utf8DotEnvReader(Encoding.UTF8.GetBytes(text));
        string? readBack = null;
        while (reader.Read())
        {
            if (reader.TokenType == DotEnvTokenType.String)
                readBack = reader.GetString();
        }

        Assert.IsTrue(text.StartsWith("KEY=\"", StringComparison.Ordinal), text);
        Assert.AreEqual(value, readBack);
    }

    /// <summary>
    /// Verifies that every value of up to three characters over the characters the quoting rules treat specially is
    /// written exactly as the replaced scalar rules of <see cref="DotEnvQuotingReference" /> write it.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenValueIsShort_ShouldWriteAsTheReplacedRulesDo()
    {
        List<string> failures = CheckWriteString(CreateShortValues(3));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that seeded random values of up to sixty-four characters, long enough for the vectorized searches, are
    /// written exactly as the replaced scalar rules of <see cref="DotEnvQuotingReference" /> write them.
    /// </summary>
    [TestMethod]
    public void WriteString_WhenValueIsRandom_ShouldWriteAsTheReplacedRulesDo()
    {
        List<string> failures = CheckWriteString(CreateRandomValues(2000));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that every value of up to four characters over the characters the quoting rules treat specially, and
    /// many more seeded random values, are written exactly as the replaced scalar rules write them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteString_WhenValueIsShortOrRandom_ForAWideSweep_ShouldWriteAsTheReplacedRulesDo()
    {
        List<string> failures = CheckWriteString([.. CreateShortValues(4), .. CreateRandomValues(100_000)]);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Checks that each value is written as the replaced rules write it, followed by a line feed.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <returns>A description of each value written differently.</returns>
    private static List<string> CheckWriteString(List<string> values)
    {
        var failures = new List<string>();
        foreach (string value in values)
        {
            byte[] actual = WriteWith((ref Utf8DotEnvWriter writer) => writer.WriteString(value), export: false);
            byte[] expected = Encoding.UTF8.GetBytes(DotEnvQuotingReference.ValueText(value) + "\n");
            if (!actual.AsSpan().SequenceEqual(expected))
                failures.Add($"{Convert.ToHexString(Encoding.UTF8.GetBytes(value))}: {Convert.ToHexString(actual)}, expected {Convert.ToHexString(expected)}");
        }

        return failures;
    }
}
