// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvWriterTests.IsPlainAscii.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Text.Serialization;

namespace Bodu.Text.DotEnv.Writer;

public partial class Utf8DotEnvWriterTests
{
    /// <summary>
    /// Verifies that a value is plain ASCII exactly when each of its characters lies between a space and <c>~</c> and is
    /// none of a quote, a backslash and <c>#</c>, its first is neither a space nor an apostrophe and its last is not a
    /// space, for every character at every position of values either side of the vector widths, every short value over
    /// the quoting alphabet and seeded random values.
    /// </summary>
    [TestMethod]
    public void IsPlainAscii_WhenValueHoldsAnyCharacterAtAnyPosition_ShouldAcceptPrintableAsciiThatNeedsNoQuoting()
    {
        var failures = new List<string>();
        foreach (string value in CandidateValues())
        {
            bool expected = value.All(static c => c is >= ' ' and <= '~' and not ('"' or '#' or '\\'))
                && (value.Length == 0 || (value[0] is not (' ' or '\'') && value[^1] != ' '));
            if (Utf8DotEnvWriter.IsPlainAscii(value) != expected)
                failures.Add($"{Convert.ToHexString(Encoding.UTF8.GetBytes(value))}: {!expected}, expected {expected}");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that every plain ASCII value is one the quoting rules leave unquoted, and that its UTF-8 is one byte for
    /// each of its characters, so that narrowing it gives the bytes encoding it would.
    /// </summary>
    [TestMethod]
    public void IsPlainAscii_WhenValueIsPlainAscii_ShouldNeedNoQuotingAndBeOneByteACharacter()
    {
        var failures = new List<string>();
        foreach (string value in CandidateValues().Where(Utf8DotEnvWriter.IsPlainAscii))
        {
            if (DotEnvQuotingReference.NeedsQuoting(value) || Encoding.UTF8.GetByteCount(value) != value.Length)
                failures.Add(Convert.ToHexString(Encoding.UTF8.GetBytes(value)));
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Gets the values the plain ASCII tests try: every character at every position of the placed texts, every short
    /// value over the quoting alphabet, and seeded random values.
    /// </summary>
    /// <returns>The values.</returns>
    private static IEnumerable<string> CandidateValues() =>
        PlacedCharacterTexts.Create().Concat(CreateShortValues(3)).Concat(CreateRandomValues(2000));
}
