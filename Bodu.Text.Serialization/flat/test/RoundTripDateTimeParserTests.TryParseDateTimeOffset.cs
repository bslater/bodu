// ---------------------------------------------------------------------------------------------------------------
// <copyright file="RoundTripDateTimeParserTests.TryParseDateTimeOffset.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class RoundTripDateTimeParserTests
{
    /// <summary>
    /// Verifies that the round-trip text of a <see cref="DateTimeOffset" /> with <c>Z</c> or an offset, with a fraction
    /// of each length, is accepted from characters and from UTF-8 and read as the value, the ticks and the offset the
    /// lenient parser gives it.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("2025-04-01T09:30:15.0000000+10:00")]
    [DataRow("2026-02-03T04:05:06Z")]
    [DataRow("2026-02-03T04:05:06.1+00:00")]
    [DataRow("2026-02-03T04:05:06.12-00:00")]
    [DataRow("2026-02-03T04:05:06.123+05:45")]
    [DataRow("2026-02-03T04:05:06.1234-09:30")]
    [DataRow("2026-02-03T04:05:06.12345+14:00")]
    [DataRow("2026-02-03T04:05:06.123456-14:00")]
    [DataRow("2026-02-03T04:05:06.1234567+13:59")]
    [DataRow("2024-02-29T23:59:59.9999999-01:15")]
    [DataRow("0002-01-01T00:00:00+14:00")]
    [DataRow("9998-12-31T23:59:59.9999999-14:00")]
    public void TryParseDateTimeOffset_WhenTextHasZOrAnOffset_ShouldReturnTheLenientParsersValue(string text)
    {
        string? failure = CheckDateTimeOffset(text, out bool accepted);

        Assert.IsTrue(accepted, text);
        Assert.IsNull(failure, failure);
    }

    /// <summary>
    /// Verifies that the round-trip text a <see cref="DateTimeOffset" /> writes is read back as the value written, every
    /// tick and the offset included, at offsets either side of zero and at the largest.
    /// </summary>
    [TestMethod]
    public void TryParseDateTimeOffset_WhenTextIsWhatTheValueWrites_ShouldReturnTheValueWritten()
    {
        DateTimeOffset[] values =
        [
            new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.FromHours(10)).AddTicks(1234567),
            new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.Zero).AddTicks(1),
            new DateTimeOffset(2026, 2, 3, 4, 5, 6, TimeSpan.FromMinutes(-570)),
            new DateTimeOffset(2, 1, 1, 0, 0, 0, TimeSpan.FromHours(14)),
            new DateTimeOffset(9998, 12, 31, 23, 59, 59, TimeSpan.FromHours(-14)).AddTicks(9999999),
        ];

        foreach (DateTimeOffset value in values)
        {
            string text = value.ToString("O", CultureInfo.InvariantCulture);

            Assert.IsTrue(RoundTripDateTimeParser.TryParseDateTimeOffset(text.AsSpan(), out DateTimeOffset parsed), text);
            Assert.AreEqual(value.Ticks, parsed.Ticks, text);
            Assert.AreEqual(value.Offset, parsed.Offset, text);
            Assert.IsTrue(RoundTripDateTimeParser.TryParseDateTimeOffset(Encoding.UTF8.GetBytes(text), out DateTimeOffset parsedUtf8), text);
            Assert.AreEqual(value.Ticks, parsedUtf8.Ticks, text);
            Assert.AreEqual(value.Offset, parsedUtf8.Offset, text);
        }
    }

    /// <summary>
    /// Verifies that a <see cref="DateTimeOffset" /> text with no zone is declined, from characters and from UTF-8,
    /// since the lenient parser gives it the machine's local offset.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("2026-02-03T04:05:06")]
    [DataRow("2026-02-03T04:05:06.1234567")]
    [DataRow("2024-02-29T23:59:59.9999999")]
    [DataRow("0002-01-01T00:00:00")]
    public void TryParseDateTimeOffset_WhenTextHasNoZone_ShouldDecline(string text)
    {
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTimeOffset(text.AsSpan(), out DateTimeOffset value), text);
        Assert.AreEqual(default, value, text);
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTimeOffset(Encoding.UTF8.GetBytes(text), out _), text);
    }

    /// <summary>
    /// Verifies that an offset beyond 14 hours, with 60 minutes or more, or in any form but <c>+hh:mm</c> and
    /// <c>-hh:mm</c>, is declined from characters and from UTF-8.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("2026-02-03T04:05:06+14:01")]
    [DataRow("2026-02-03T04:05:06-14:01")]
    [DataRow("2026-02-03T04:05:06+15:00")]
    [DataRow("2026-02-03T04:05:06+10:60")]
    [DataRow("2026-02-03T04:05:06+99:99")]
    [DataRow("2026-02-03T04:05:06+1000")]
    [DataRow("2026-02-03T04:05:06+10")]
    [DataRow("2026-02-03T04:05:06+10:00:00")]
    [DataRow("2026-02-03T04:05:06+1:00")]
    [DataRow("2026-02-03T04:05:06−10:00")]
    [DataRow("2026-02-03T04:05:06 +10:00")]
    [DataRow("2026-02-03T04:05:06Z+10:00")]
    public void TryParseDateTimeOffset_WhenOffsetIsOutOfRangeOrForm_ShouldDecline(string text)
    {
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTimeOffset(text.AsSpan(), out _), text);
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTimeOffset(Encoding.UTF8.GetBytes(text), out _), text);
    }

    /// <summary>
    /// Verifies that a text whose instant lies within a day of an end of the calendar, in the years 1 and 9999, is
    /// declined from characters and from UTF-8, whatever its offset.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("0001-01-01T00:00:00Z")]
    [DataRow("0001-01-01T00:00:00+14:00")]
    [DataRow("0001-01-01T13:59:59-14:00")]
    [DataRow("9999-12-31T23:59:59.9999999Z")]
    [DataRow("9999-12-31T23:59:59.9999999-14:00")]
    [DataRow("9999-01-01T00:00:00+01:00")]
    public void TryParseDateTimeOffset_WhenYearIsAnEndOfTheCalendar_ShouldDecline(string text)
    {
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTimeOffset(text.AsSpan(), out _), text);
        Assert.IsFalse(RoundTripDateTimeParser.TryParseDateTimeOffset(Encoding.UTF8.GetBytes(text), out _), text);
    }

    /// <summary>
    /// Verifies that every offset from <c>-14:00</c> to <c>+14:00</c> by quarter hours, and every minute of the hours
    /// at the ends of the range, is accepted and read as the lenient parser reads it.
    /// </summary>
    [TestMethod]
    public void TryParseDateTimeOffset_WhenOffsetIsInRange_ShouldReadItAsTheLenientParserDoes()
    {
        var failures = new List<string>();
        var offsets = new List<int>();
        for (int minutes = -14 * 60; minutes <= 14 * 60; minutes += 15)
            offsets.Add(minutes);

        for (int minute = 1; minute < 60; minute++)
        {
            offsets.Add((13 * 60) + minute);
            offsets.Add(-((13 * 60) + minute));
            offsets.Add(minute);
            offsets.Add(-minute);
        }

        foreach (int minutes in offsets)
        {
            int magnitude = Math.Abs(minutes);
            string offset = string.Create(CultureInfo.InvariantCulture, $"{(minutes < 0 ? '-' : '+')}{magnitude / 60:D2}:{magnitude % 60:D2}");
            foreach (string stem in new[] { "2026-02-03T04:05:06", "2026-02-03T04:05:06.1234567", "0002-01-01T00:00:00", "9998-12-31T23:59:59.9999999" })
            {
                string text = stem + offset;
                if (CheckDateTimeOffset(text, out bool accepted) is { } failure)
                    failures.Add(failure);
                else if (!accepted)
                    failures.Add($"{text}: declined");
            }
        }

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that across the boundaries of every field, each text the parser accepts is read as the lenient parser
    /// reads it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseDateTimeOffset_WhenFieldsSweepTheirBoundaries_ShouldAgreeWithTheLenientParser()
    {
        var failures = new List<string>();
        foreach (string text in CreateBoundaryTexts())
        {
            if (CheckDateTimeOffset(text, out _) is { } failure)
                failures.Add(failure);
        }

        Assert.IsEmpty(failures, Summarize(failures));
    }

    /// <summary>
    /// Verifies that each seeded random round-trip text, and each text one change away from it, that the parser accepts
    /// is read as the lenient parser reads it.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryParseDateTimeOffset_WhenTextIsMutated_ShouldAgreeWithTheLenientParser()
    {
        List<string> failures = CheckAll(CreateMutatedTexts(150), out int accepted);

        Assert.IsEmpty(failures, Summarize(failures));
        Assert.IsGreaterThan(100, accepted);
    }
}
