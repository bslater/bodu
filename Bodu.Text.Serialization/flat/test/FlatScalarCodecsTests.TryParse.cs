// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecsTests.TryParse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Serialization;

public sealed partial class FlatScalarCodecsTests
{
    /// <summary>
    /// Verifies that every codec, under both policies, parses an edge text it accepts to exactly the value the string
    /// codec parses, from a span and from a string alike.
    /// </summary>
    [TestMethod]
    public void TryParse_WhenTextIsAnEdgeCase_ShouldParseAsInvariantScalarCodecParses()
    {
        List<string> failures = CheckEveryType(nameof(CheckParse), [s_edgeTexts]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that the codecs of <see cref="DateTime" /> and <see cref="DateTimeOffset" />, and of their nullable
    /// forms, under both policies, parse each date text from a span and from a string exactly as the invariant culture's
    /// lenient parser parses it with <see cref="DateTimeStyles.RoundtripKind" />, ticks, kind and offset included, and
    /// decline each text that parser rejects.
    /// </summary>
    [TestMethod]
    public void TryParse_WhenTextIsADate_ShouldParseAsTheLenientParserParses()
    {
        List<string> failures =
        [
            .. CheckParseOfDates<DateTime>(), .. CheckParseOfDates<DateTime?>(),
            .. CheckParseOfDates<DateTimeOffset>(), .. CheckParseOfDates<DateTimeOffset?>(),
        ];

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that every codec but the <see cref="Uri" /> codec accepts each text the string codec writes and can read
    /// back, and parses it to the string codec's value, so that what the line formats write binds without the string
    /// codec.
    /// </summary>
    [TestMethod]
    public void TryParse_WhenTextIsWhatInvariantScalarCodecWrites_ShouldParseIt()
    {
        List<string> failures = CheckEveryType(nameof(CheckParseOfWrittenText), 40);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that the <see cref="Uri" /> codec declines every text, so that a <see cref="Uri" /> member is always
    /// created as the string codec creates it.
    /// </summary>
    [TestMethod]
    public void TryParse_WhenTypeIsUri_ShouldDecline()
    {
        FlatScalarCodec<Uri> codec = GetCodec<Uri>();

        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (string text in s_edgeTexts)
            {
                Assert.IsFalse(codec.TryParse(text.AsSpan(), policy, out _), Show(text));
                Assert.IsFalse(codec.TryParse(text, policy, out _), Show(text));
            }
        }
    }

    /// <summary>
    /// Verifies that every codec, under both policies, parses each text of up to four characters over the grammars'
    /// alphabets that it accepts to exactly the value the string codec parses.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParse_WhenTextIsShort_ShouldParseAsInvariantScalarCodecParses()
    {
        List<string> failures = CheckEveryType(nameof(CheckParse), [CreateShortTexts()]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that every codec, under both policies, parses each of a set of seeded random texts that it accepts to
    /// exactly the value the string codec parses.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParse_WhenTextIsRandom_ShouldParseAsInvariantScalarCodecParses()
    {
        List<string> failures = CheckEveryType(nameof(CheckParse), [CreateRandomTexts(5000)]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Checks that a codec parses each of a set of texts it accepts, from a span and from a string, to the string
    /// codec's value.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="texts">The texts.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckParse<T>(string[] texts)
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (string text in texts)
            {
                // A text of a time without a date parses to the current date, so a disagreement is checked again once,
                // in case the date changed between the parses.
                if (CheckParseOnce(codec, text, policy) is not null && CheckParseOnce(codec, text, policy) is { } failure)
                    failures.Add(failure);
            }
        }

        return failures;
    }

    /// <summary>
    /// Checks once that a codec parses a text, if it accepts it, to the string codec's value.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="codec">The codec.</param>
    /// <param name="text">The text.</param>
    /// <param name="policy">The policy.</param>
    /// <returns>A description of the disagreement, or <see langword="null" /> if there is none.</returns>
    private static string? CheckParseOnce<T>(FlatScalarCodec<T> codec, string text, InvariantScalarCodec.Policy policy)
    {
        bool parsed = codec.TryParse(text.AsSpan(), policy, out T value);
        bool parsedString = codec.TryParse(text, policy, out T stringValue);
        if (parsed != parsedString || (parsed && !AreSame(value, stringValue)))
            return $"{typeof(T)} {policy} {Show(text)}: the span gives {parsed} {ShowValue(value)}, the string {parsedString} {ShowValue(stringValue)}";

        if (parsed && (!TryParseWithOracle(text, typeof(T), policy, out object? expected) || !AreSame(expected, value)))
            return $"{typeof(T)} {policy} {Show(text)}: the codec parses {ShowValue(value)}, the string codec {ShowValue(expected)}";

        return null;
    }

    /// <summary>
    /// Checks that a date codec parses each date text, from a span and from a string, exactly as the lenient parser
    /// parses it, and declines each text that parser rejects.
    /// </summary>
    /// <typeparam name="T">
    /// The scalar type of the codec: <see cref="DateTime" />, <see cref="DateTimeOffset" />, or a nullable form of one.
    /// </typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckParseOfDates<T>()
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (string text in s_dateTexts)
            {
                bool expectedParsed = TryParseDate(text, typeof(T), out object? expected);
                bool parsed = codec.TryParse(text.AsSpan(), policy, out T value);
                bool parsedString = codec.TryParse(text, policy, out T stringValue);
                if (parsed != expectedParsed || parsedString != expectedParsed
                    || (expectedParsed && (!AreSame(expected, value) || !AreSame(expected, stringValue))))
                {
                    failures.Add($"{typeof(T)} {policy} {Show(text)}: the span gives {parsed} {ShowValue(value)}, the string {parsedString} {ShowValue(stringValue)}, the lenient parser {expectedParsed} {ShowValue(expected)}");
                }
            }
        }

        return failures;
    }

    /// <summary>
    /// Checks that a codec accepts each text the string codec writes for the type's values and can read back, and parses
    /// it to the string codec's value.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="randomCount">The number of random values beside the edge values.</param>
    /// <returns>A description of each text the codec declined or parsed differently.</returns>
    private static List<string> CheckParseOfWrittenText<T>(int randomCount)
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        FlatScalarKind kind = InvariantScalarCodec.Classify(typeof(T));
        var failures = new List<string>();

        // The Uri codec declines every text, as TryParse_WhenTypeIsUri_ShouldDecline pins.
        if (kind == FlatScalarKind.Uri)
            return failures;

        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (object? original in CreateValues(typeof(T), randomCount))
            {
                string text = InvariantScalarCodec.Format(original, kind, policy);
                if (!TryParseWithOracle(text, typeof(T), policy, out object? expected))
                    continue;

                if (!codec.TryParse(text.AsSpan(), policy, out T value) || !AreSame(expected, value))
                    failures.Add($"{typeof(T)} {policy} {Show(text)}, written for {ShowValue(original)}: the codec gives {ShowValue(value)}, the string codec {ShowValue(expected)}");
            }
        }

        return failures;
    }
}
