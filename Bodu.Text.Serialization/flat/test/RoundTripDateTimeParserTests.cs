// ---------------------------------------------------------------------------------------------------------------
// <copyright file="RoundTripDateTimeParserTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Serialization;

/// <summary>
/// Provides tests for <see cref="RoundTripDateTimeParser" />, which reads the round-trip text of a date and time without
/// the lenient parser: every value it gives is held to the value that parser gives the same text with the invariant
/// culture and <see cref="DateTimeStyles.RoundtripKind" />, the ticks, the kind and the offset included, and to the
/// round-trip text that value writes, and its UTF-8 and character overloads are held to each other.
/// </summary>
/// <remarks>
/// A decline is never a failure, since the callers then parse the text as they always have; the tests require the
/// parser to accept the round-trip texts the formats write, and to decline the texts whose value the lenient parser
/// takes from the machine's time zone, whatever that zone is.
/// </remarks>
[TestClass]
public sealed partial class RoundTripDateTimeParserTests
{
    /// <summary>The seed of the random texts, fixed so that a failure reproduces.</summary>
    private const int Seed = 20261130;

    /// <summary>The number of failures a failed test lists in its message.</summary>
    private const int ReportedFailures = 12;

    /// <summary>The characters a mutation puts in place of a character, or adds: those of the form, and those near them.</summary>
    private const string MutationAlphabet = "0123456789-:T.Z+ tz,/ ٣Ｚ０−";

    /// <summary>
    /// Checks the parser against the lenient parser on one text, as a <see cref="DateTime" />.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="accepted">When this method returns, whether the parser accepted the text.</param>
    /// <returns>A description of a disagreement, or <see langword="null" /> when there is none.</returns>
    private static string? CheckDateTime(string text, out bool accepted)
    {
        accepted = RoundTripDateTimeParser.TryParseDateTime(text.AsSpan(), out DateTime value);
        bool acceptedUtf8 = RoundTripDateTimeParser.TryParseDateTime(Encoding.UTF8.GetBytes(text), out DateTime utf8Value);
        if (accepted != acceptedUtf8 || value.Ticks != utf8Value.Ticks || value.Kind != utf8Value.Kind)
            return $"{FlatScalarCodecsTests.Show(text)}: the characters give {accepted} {Describe(value)}, the bytes {acceptedUtf8} {Describe(utf8Value)}";

        if (!accepted)
            return null;

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime expected)
            || expected.Ticks != value.Ticks
            || expected.Kind != value.Kind
            || expected.ToString("O", CultureInfo.InvariantCulture) != value.ToString("O", CultureInfo.InvariantCulture))
        {
            return $"{FlatScalarCodecsTests.Show(text)}: the parser gives {Describe(value)}, the lenient parser {Describe(expected)}";
        }

        return null;
    }

    /// <summary>
    /// Checks the parser against the lenient parser on one text, as a <see cref="DateTimeOffset" />.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="accepted">When this method returns, whether the parser accepted the text.</param>
    /// <returns>A description of a disagreement, or <see langword="null" /> when there is none.</returns>
    private static string? CheckDateTimeOffset(string text, out bool accepted)
    {
        accepted = RoundTripDateTimeParser.TryParseDateTimeOffset(text.AsSpan(), out DateTimeOffset value);
        bool acceptedUtf8 = RoundTripDateTimeParser.TryParseDateTimeOffset(Encoding.UTF8.GetBytes(text), out DateTimeOffset utf8Value);
        if (accepted != acceptedUtf8 || value.Ticks != utf8Value.Ticks || value.Offset != utf8Value.Offset)
            return $"{FlatScalarCodecsTests.Show(text)}: the characters give {accepted} {Describe(value)}, the bytes {acceptedUtf8} {Describe(utf8Value)}";

        if (!accepted)
            return null;

        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset expected)
            || expected.Ticks != value.Ticks
            || expected.Offset != value.Offset
            || expected.UtcTicks != value.UtcTicks
            || expected.ToString("O", CultureInfo.InvariantCulture) != value.ToString("O", CultureInfo.InvariantCulture))
        {
            return $"{FlatScalarCodecsTests.Show(text)}: the parser gives {Describe(value)}, the lenient parser {Describe(expected)}";
        }

        return null;
    }

    /// <summary>
    /// Checks the parser against the lenient parser on each of a set of texts, as both types.
    /// </summary>
    /// <param name="texts">The texts.</param>
    /// <param name="accepted">When this method returns, the number of texts the parser accepted as either type.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckAll(IEnumerable<string> texts, out int accepted)
    {
        var failures = new List<string>();
        accepted = 0;
        foreach (string text in texts)
        {
            if (CheckDateTime(text, out bool dateTimeAccepted) is { } dateTimeFailure)
                failures.Add("DateTime " + dateTimeFailure);

            if (CheckDateTimeOffset(text, out bool dateTimeOffsetAccepted) is { } dateTimeOffsetFailure)
                failures.Add("DateTimeOffset " + dateTimeOffsetFailure);

            if (dateTimeAccepted || dateTimeOffsetAccepted)
                accepted++;
        }

        return failures;
    }

    /// <summary>
    /// Creates texts that sweep each field across its boundaries: the last day of every month and the days either side
    /// of it in years at the edges of the calendar and of the leap-year rules, every edge of the hour, the minute and the
    /// second, and fractions of every length, each with no zone, with <c>Z</c> and with an offset.
    /// </summary>
    /// <returns>The texts.</returns>
    private static IEnumerable<string> CreateBoundaryTexts()
    {
        int[] years = [0, 1, 2, 3, 4, 99, 100, 400, 1600, 1900, 2000, 2023, 2024, 2100, 2400, 9997, 9998, 9999];
        string[] zones = [string.Empty, "Z", "+00:00", "+14:00", "-14:00"];
        foreach (int year in years)
        {
            for (int month = 0; month <= 13; month++)
            {
                int last = month is >= 1 and <= 12 && year >= 1 ? DateTime.DaysInMonth(year, month) : 31;
                foreach (int day in new[] { 0, 1, last - 1, last, last + 1 })
                {
                    foreach (string zone in zones)
                        yield return Text(year, month, day, "12:34:56", zone);
                }
            }
        }

        foreach (int hour in new[] { 0, 1, 22, 23, 24, 99 })
        {
            foreach (int minute in new[] { 0, 1, 58, 59, 60, 99 })
            {
                foreach (int second in new[] { 0, 1, 58, 59, 60, 61, 99 })
                {
                    string time = string.Create(CultureInfo.InvariantCulture, $"{hour:D2}:{minute:D2}:{second:D2}");
                    foreach (string zone in zones)
                        yield return Text(2024, 2, 29, time, zone);
                }
            }
        }

        foreach (string fraction in CreateFractions())
        {
            foreach (string zone in zones)
                yield return "2024-02-29T23:59:59." + fraction + zone;
        }
    }

    /// <summary>
    /// Creates fractions of a second of one to nine digits: all zeros, all nines, a one before zeros, zeros before a
    /// one, and seeded random digits.
    /// </summary>
    /// <returns>The fractions.</returns>
    private static IEnumerable<string> CreateFractions()
    {
        var random = new Random(Seed);
        for (int digits = 1; digits <= 9; digits++)
        {
            yield return new string('0', digits);
            yield return new string('9', digits);
            yield return "1" + new string('0', digits - 1);
            yield return new string('0', digits - 1) + "1";
            for (int i = 0; i < 20; i++)
                yield return string.Concat(Enumerable.Range(0, digits).Select(_ => (char)('0' + random.Next(10))));
        }
    }

    /// <summary>
    /// Creates seeded random round-trip texts, most of them in range, and every text one change away from each: a
    /// character removed, replaced, or added, from an alphabet of the form's characters and characters near them.
    /// </summary>
    /// <param name="count">The number of random texts.</param>
    /// <returns>The texts.</returns>
    private static IEnumerable<string> CreateMutatedTexts(int count)
    {
        var random = new Random(Seed);
        for (int n = 0; n < count; n++)
        {
            string text = RandomText(random);
            yield return text;
            for (int i = 0; i < text.Length; i++)
            {
                yield return text.Remove(i, 1);
                foreach (char c in MutationAlphabet)
                {
                    yield return text[..i] + c + text[(i + 1)..];
                    yield return text.Insert(i, c.ToString());
                }
            }

            foreach (char c in MutationAlphabet)
                yield return text + c;
        }
    }

    /// <summary>
    /// Creates a random round-trip text: a year anywhere in the calendar or at its ends, a day of the month, a time, a
    /// fraction of up to eight digits, and no zone, <c>Z</c> or an offset of up to 14 hours.
    /// </summary>
    /// <param name="random">The random generator.</param>
    /// <returns>The text.</returns>
    private static string RandomText(Random random)
    {
        int year = random.Next(4) switch
        {
            0 => random.Next(0, 10000),
            1 => random.Next(0, 100),
            2 => random.Next(9990, 10000),
            _ => random.Next(1900, 2100),
        };
        int month = random.Next(1, 13);
        int day = random.Next(1, 32);
        if (year >= 1 && day > DateTime.DaysInMonth(year, month))
            day = DateTime.DaysInMonth(year, month);

        string time = string.Create(CultureInfo.InvariantCulture, $"{random.Next(24):D2}:{random.Next(60):D2}:{random.Next(60):D2}");
        int digits = random.Next(9);
        if (digits > 0)
            time += "." + string.Concat(Enumerable.Range(0, digits).Select(_ => (char)('0' + random.Next(10))));

        string zone = random.Next(4) switch
        {
            0 => string.Empty,
            1 => "Z",
            _ => string.Create(CultureInfo.InvariantCulture, $"{(random.Next(2) == 0 ? '+' : '-')}{random.Next(15):D2}:{random.Next(4) * 15:D2}"),
        };

        return Text(year, month, day, time, zone);
    }

    /// <summary>
    /// Writes a round-trip text from its fields.
    /// </summary>
    /// <param name="year">The year, written with four digits.</param>
    /// <param name="month">The month, written with two digits.</param>
    /// <param name="day">The day, written with two digits.</param>
    /// <param name="time">The time of day, with any fraction.</param>
    /// <param name="zone">The zone: empty, <c>Z</c>, or an offset.</param>
    /// <returns>The text.</returns>
    private static string Text(int year, int month, int day, string time, string zone) =>
        string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}-{day:D2}T{time}{zone}");

    /// <summary>
    /// Describes a <see cref="DateTime" /> for a failure message: its round-trip text and its kind.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The description.</returns>
    private static string Describe(DateTime value) =>
        value.ToString("O", CultureInfo.InvariantCulture) + " " + value.Kind;

    /// <summary>
    /// Describes a <see cref="DateTimeOffset" /> for a failure message: its round-trip text.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The description.</returns>
    private static string Describe(DateTimeOffset value) =>
        value.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>
    /// Summarizes a list of failures for an assertion message: their number and the first few.
    /// </summary>
    /// <param name="failures">The failures.</param>
    /// <returns>The summary.</returns>
    private static string Summarize(List<string> failures) =>
        failures.Count + " failure(s) on .NET " + Environment.Version + " in time zone " + TimeZoneInfo.Local.Id + ":"
        + Environment.NewLine + string.Join(Environment.NewLine, failures.Take(ReportedFailures));
}
