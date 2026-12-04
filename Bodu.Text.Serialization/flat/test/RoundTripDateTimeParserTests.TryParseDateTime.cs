// ---------------------------------------------------------------------------------------------------------------
// <copyright file="RoundTripDateTimeParserTests.TryParseDateTime.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class RoundTripDateTimeParserTests
{
    /// <summary>
    /// Verifies that the round-trip text of a <see cref="DateTime" /> with no zone or with <c>Z</c>, with a fraction of
    /// each length, is accepted from characters and from UTF-8 and read as the value, the ticks and the kind the lenient
    /// parser gives it.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("2025-04-01T09:30:15")]
    [DataRow("2026-02-03T04:05:06.0000000Z")]
    [DataRow("2026-02-03T04:05:06Z")]
    [DataRow("2026-02-03T04:05:06.1")]
    [DataRow("2026-02-03T04:05:06.12Z")]
    [DataRow("2026-02-03T04:05:06.123")]
    [DataRow("2026-02-03T04:05:06.1234Z")]
    [DataRow("2026-02-03T04:05:06.12345")]
    [DataRow("2026-02-03T04:05:06.123456Z")]
    [DataRow("2026-02-03T04:05:06.1234567")]
    [DataRow("2026-02-03T04:05:06.9999999Z")]
    [DataRow("2024-02-29T23:59:59.9999999")]
    [DataRow("2000-02-29T00:00:00Z")]
    [DataRow("2400-02-29T00:00:00")]
    [DataRow("0002-01-01T00:00:00Z")]
    [DataRow("0050-06-15T12:00:00")]
    [DataRow("9998-12-31T23:59:59.9999999Z")]
    public void TryParseDateTime_WhenTextIsTheRoundTripForm_ShouldReturnTheLenientParsersValue(string text)
    {
        string? failure = CheckDateTime(text, out bool accepted);

        Assert.IsTrue(accepted, text);
        Assert.IsNull(failure, failure);
    }

    /// <summary>
    /// Verifies that the round-trip text a <see cref="DateTime" /> of each kind but local writes is read back as the
    /// value written, every tick and the kind included.
    /// </summary>
    [TestMethod]
    public void TryParseDateTime_WhenTextIsWhatTheValueWrites_ShouldReturnTheValueWritten()
    {
        DateTime[] values =
        [
            new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc).AddTicks(1234567),
            new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Unspecified).AddTicks(1),
            new DateTime(2, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(9998, 12, 31, 23, 59, 59, DateTimeKind.Unspecified).AddTicks(9999999),
        ];

        foreach (DateTime value in values)
        {
            string text = value.ToString("O", CultureInfo.InvariantCulture);

            Assert.IsTrue(RoundTripDateTimeParser.TryParseDateTime(text.AsSpan(), out DateTime parsed), text);
            Assert.AreEqual(value.Ticks, parsed.Ticks, text);
            Assert.AreEqual(value.Kind, parsed.Kind, text);
            Assert.IsTrue(RoundTripDateTimeParser.TryParseDateTime(Encoding.UTF8.GetBytes(text), out DateTime parsedUtf8), text);
            Assert.AreEqual(value.Ticks, parsedUtf8.Ticks, text);
            Assert.AreEqual(value.Kind, parsedUtf8.Kind, text);
        }
    }

    /// <summary>
    /// Verifies that a <see cref="DateTime" /> text with an offset is declined, from characters and from UTF-8, since the
    /// lenient parser converts it to the machine's local time.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("2026-02-03T04:05:06+00:00")]
    [DataRow("2026-02-03T04:05:06-00:00")]
    [DataRow("2026-02-03T04:05:06.1234567+10:00")]
    [DataRow("2026-02-03T04:05:06-09:30")]
    [DataRow("2026-02-03T04:05:06+14:00")]
    [DataRow("2026-02-03T04:05:06-14:00")]
    public void TryParseDateTime_WhenTextHasAnOffset_ShouldDecline(string text)
    {
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTime(text.AsSpan(), out DateTime value), text);
        Assert.AreEqual(default, value, text);
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTime(Encoding.UTF8.GetBytes(text), out _), text);
    }

    /// <summary>
    /// Verifies that a text that is not the round-trip form, or whose fields are out of range, or whose value lies within
    /// a day of an end of the calendar, is declined from characters and from UTF-8, whatever the lenient parser makes of
    /// it.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("2026-02-03t04:05:06Z")]
    [DataRow("2026-02-03T04:05:06z")]
    [DataRow("2026-02-03 04:05:06Z")]
    [DataRow("2026-02-03T04:05:06.12345678Z")]
    [DataRow("2026-02-03T04:05:06.")]
    [DataRow("2026-02-03T04:05:06,5Z")]
    [DataRow("2026-02-03T23:59:60Z")]
    [DataRow("2026-02-03T24:00:00")]
    [DataRow("2026-02-03T23:60:00")]
    [DataRow("2026-13-03T04:05:06")]
    [DataRow("2026-00-03T04:05:06")]
    [DataRow("2026-04-31T04:05:06")]
    [DataRow("2026-02-00T04:05:06")]
    [DataRow("1900-02-29T00:00:00")]
    [DataRow("2023-02-29T00:00:00Z")]
    [DataRow("2100-02-29T00:00:00")]
    [DataRow("0000-01-01T00:00:00")]
    [DataRow("0001-01-01T00:00:00")]
    [DataRow("0001-12-31T23:59:59Z")]
    [DataRow("9999-01-01T00:00:00")]
    [DataRow("9999-12-31T23:59:59.9999999Z")]
    [DataRow(" 2026-02-03T04:05:06Z")]
    [DataRow("2026-02-03T04:05:06Z ")]
    [DataRow("2026-02-03T04:05")]
    [DataRow("2026-02-03")]
    [DataRow("2026-2-03T04:05:06")]
    [DataRow("+2026-02-03T04:05:06")]
    [DataRow("2026/02/03T04:05:06")]
    [DataRow("2026-02-03T04:05:06ZZ")]
    [DataRow("2026-02-03T04:05:06 ")]
    [DataRow("2026-02-03T04:05:06Ｚ")]
    [DataRow("٢026-02-03T04:05:06")]
    [DataRow("２026-02-03T04:05:06")]
    [DataRow("")]
    public void TryParseDateTime_WhenTextIsNotTheRoundTripForm_ShouldDecline(string text)
    {
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTime(text.AsSpan(), out _), text);
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTime(Encoding.UTF8.GetBytes(text), out _), text);
    }

    /// <summary>
    /// Verifies that a fraction of a second of each length from one digit to seven is read as the ticks the lenient
    /// parser gives it, every fraction of one, two and three digits and seeded fractions of four to seven, and that a
    /// fraction of eight digits or more is declined.
    /// </summary>
    [TestMethod]
    public void TryParseDateTime_WhenFractionHasEachLength_ShouldReadItAsTheLenientParserDoes()
    {
        var failures = new List<string>();
        var random = new Random(Seed);
        for (int digits = 1; digits <= 9; digits++)
        {
            int count = digits <= 3 ? (int)Math.Pow(10, digits) : 2000;
            for (int i = 0; i < count; i++)
            {
                string fraction = digits <= 3
                    ? i.ToString("D" + digits, CultureInfo.InvariantCulture)
                    : string.Concat(Enumerable.Range(0, digits).Select(_ => (char)('0' + random.Next(10))));
                string text = "2026-02-03T04:05:06." + fraction + "Z";

                if (CheckDateTime(text, out bool accepted) is { } failure)
                    failures.Add(failure);
                else if (accepted != digits <= 7)
                    failures.Add($"{text}: accepted {accepted}");
            }
        }

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that across the boundaries of every field, each text the parser accepts is read as the lenient parser
    /// reads it, and that the parser accepts every text in range with no zone or with <c>Z</c>.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseDateTime_WhenFieldsSweepTheirBoundaries_ShouldAgreeWithTheLenientParser()
    {
        var failures = new List<string>();
        foreach (string text in CreateBoundaryTexts())
        {
            if (CheckDateTime(text, out bool accepted) is { } failure)
            {
                failures.Add(failure);
                continue;
            }

            if (!accepted && IsInRangeWithoutOffset(text) && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
                failures.Add($"{text}: declined");
        }

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that each seeded random round-trip text, and each text one change away from it, that the parser accepts
    /// is read as the lenient parser reads it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseDateTime_WhenTextIsMutated_ShouldAgreeWithTheLenientParser()
    {
        var failures = new List<string>();
        int accepted = 0;
        foreach (string text in CreateMutatedTexts(150))
        {
            if (CheckDateTime(text, out bool textAccepted) is { } failure)
                failures.Add(failure);

            if (textAccepted)
                accepted++;
        }

        Assert.IsEmpty(failures, Summarize(failures));
        Assert.IsGreaterThan(100, accepted);
    }

    /// <summary>
    /// Determines whether a text of the form <c>yyyy-MM-ddTHH:mm:ss</c>, with any fraction of up to seven digits and
    /// with no zone or <c>Z</c>, names a valid instant whose year lies from 2 to 9998, which the parser must accept.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true" /> when the parser must accept the text; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// The text is read as universal time, so that its year is the year written, whatever the machine's time zone.
    /// </remarks>
    private static bool IsInRangeWithoutOffset(string text) =>
        DateTime.TryParseExact(
            text,
            ["yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF", "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.FFFFFFFZ"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out DateTime value)
        && value.Year is >= 2 and <= 9998;
}
