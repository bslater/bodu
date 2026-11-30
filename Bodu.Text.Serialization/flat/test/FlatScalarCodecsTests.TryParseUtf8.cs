// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecsTests.TryParseUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class FlatScalarCodecsTests
{
    /// <summary>
    /// Byte sequences that are not valid UTF-8: stray continuation bytes, truncated, overlong and surrogate sequences,
    /// code points beyond U+10FFFF, and long runs that a codec decodes through a rented buffer.
    /// </summary>
    private static readonly byte[][] s_invalidUtf8 =
    [
        [0xFF], [0x31, 0xFF], [0xFF, 0x31], [0xC3], [0x31, 0xC3], [0xC0, 0xAF], [0xC1, 0xBF], [0xE0, 0x80, 0xAF],
        [0xED, 0xA0, 0x80], [0xED, 0xBF, 0xBF], [0xF4, 0x90, 0x80, 0x80], [0xF8, 0x88, 0x80, 0x80, 0x80], [0x80], [0xBF, 0x31],
        [0x20, 0xFE, 0x20], [0x74, 0x72, 0x75, 0x65, 0xFF], [0x2D, 0xE2, 0x88], [0x09, 0xC2], [0xE2, 0x80],
        [.. Enumerable.Repeat((byte)0xFF, 200)], [.. Enumerable.Repeat((byte)0x31, 150), 0xFF], [.. Enumerable.Repeat((byte)0x20, 140), 0xC2],
    ];

    /// <summary>
    /// Verifies that every codec, under both policies, parses the UTF-8 encoding of each edge text exactly as it parses
    /// the text, and so as the string codec parses it.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenTextIsAnEdgeCase_ShouldParseAsTheTextParses()
    {
        byte[][] inputs = [.. s_edgeTexts.Select(static text => Encoding.UTF8.GetBytes(text))];

        List<string> failures = CheckEveryType(nameof(CheckParseUtf8), [inputs]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that the codecs of <see cref="DateTime" /> and <see cref="DateTimeOffset" />, and of their nullable
    /// forms, under both policies, parse the UTF-8 encoding of each date text exactly as the invariant culture's lenient
    /// parser parses the text with <see cref="System.Globalization.DateTimeStyles.RoundtripKind" />, ticks, kind and
    /// offset included, and decline each text that parser rejects.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenTextIsADate_ShouldParseAsTheLenientParserParses()
    {
        List<string> failures =
        [
            .. CheckParseUtf8OfDates<DateTime>(), .. CheckParseUtf8OfDates<DateTime?>(),
            .. CheckParseUtf8OfDates<DateTimeOffset>(), .. CheckParseUtf8OfDates<DateTimeOffset?>(),
        ];

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that every codec, under both policies, parses bytes that are not valid UTF-8 exactly as it parses the
    /// text they decode to, each invalid sequence replaced by U+FFFD, as the readers decode the values they return.
    /// </summary>
    [TestMethod]
    public void TryParseUtf8_WhenBytesAreNotValidUtf8_ShouldParseAsTheDecodedTextParses()
    {
        List<string> failures = CheckEveryType(nameof(CheckParseUtf8), [s_invalidUtf8]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that every codec, under both policies, parses each sequence of up to two bytes, valid UTF-8 or not,
    /// exactly as it parses the text the bytes decode to.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseUtf8_WhenBytesAreShort_ShouldParseAsTheDecodedTextParses()
    {
        var inputs = new List<byte[]> { Array.Empty<byte>() };
        for (int first = 0; first < 256; first++)
        {
            inputs.Add([(byte)first]);
            for (int second = 0; second < 256; second++)
                inputs.Add([(byte)first, (byte)second]);
        }

        List<string> failures = CheckEveryType(nameof(CheckParseUtf8), [inputs.ToArray()]);

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Checks that a codec parses each of a set of byte sequences exactly as it parses the text they decode to, and that
    /// a value it parses is the string codec's.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="inputs">The byte sequences.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckParseUtf8<T>(byte[][] inputs)
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (byte[] utf8 in inputs)
            {
                // A text of a time without a date parses to the current date, so a disagreement is checked again once,
                // in case the date changed between the parses.
                if (CheckParseUtf8Once(codec, utf8, policy) is not null && CheckParseUtf8Once(codec, utf8, policy) is { } failure)
                    failures.Add(failure);
            }
        }

        return failures;
    }

    /// <summary>
    /// Checks that a date codec parses the UTF-8 encoding of each date text exactly as the lenient parser parses the
    /// text, and declines each text that parser rejects.
    /// </summary>
    /// <typeparam name="T">
    /// The scalar type of the codec: <see cref="DateTime" />, <see cref="DateTimeOffset" />, or a nullable form of one.
    /// </typeparam>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckParseUtf8OfDates<T>()
    {
        FlatScalarCodec<T> codec = GetCodec<T>();
        var failures = new List<string>();
        foreach (InvariantScalarCodec.Policy policy in s_policies)
        {
            foreach (string text in s_dateTexts)
            {
                bool expectedParsed = TryParseDate(text, typeof(T), out object? expected);
                bool parsed = codec.TryParseUtf8(Encoding.UTF8.GetBytes(text), policy, out T value);
                if (parsed != expectedParsed || (expectedParsed && !AreSame(expected, value)))
                    failures.Add($"{typeof(T)} {policy} {Show(text)}: the bytes give {parsed} {ShowValue(value)}, the lenient parser {expectedParsed} {ShowValue(expected)}");
            }
        }

        return failures;
    }

    /// <summary>
    /// Checks once that a codec parses a byte sequence exactly as it parses the text the bytes decode to, and that a value
    /// it parses is the string codec's.
    /// </summary>
    /// <typeparam name="T">The scalar type of the codec.</typeparam>
    /// <param name="codec">The codec.</param>
    /// <param name="utf8">The bytes.</param>
    /// <param name="policy">The policy.</param>
    /// <returns>A description of the disagreement, or <see langword="null" /> if there is none.</returns>
    private static string? CheckParseUtf8Once<T>(FlatScalarCodec<T> codec, byte[] utf8, InvariantScalarCodec.Policy policy)
    {
        string decoded = Encoding.UTF8.GetString(utf8);
        bool parsed = codec.TryParseUtf8(utf8, policy, out T value);
        bool parsedText = codec.TryParse(decoded.AsSpan(), policy, out T textValue);
        if (parsed != parsedText || (parsed && !AreSame(textValue, value)))
            return $"{typeof(T)} {policy} {Show(utf8)}: the bytes give {parsed} {ShowValue(value)}, the text {parsedText} {ShowValue(textValue)}";

        if (parsed && (!TryParseWithOracle(decoded, typeof(T), policy, out object? expected) || !AreSame(expected, value)))
            return $"{typeof(T)} {policy} {Show(utf8)}: the codec parses {ShowValue(value)}, the string codec {ShowValue(expected)}";

        return null;
    }
}
