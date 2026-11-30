// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.PlainDateTimes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the reading of the dates and date-times the reader reads in one pass - a full date, alone or followed by a
/// time with seconds, an optional fraction and an optional offset - on either side of every condition of that path:
/// each component's range, the separator, the fraction, the offset and its range, the instant in UTC, the spec
/// version, and the end of a block.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that a date or date-time either side of each condition of the one-pass read reads as its value, with
    /// the token kind and the token span it spells.
    /// </summary>
    /// <param name="literal">The date or date-time literal.</param>
    /// <param name="kind">The token type it reads as.</param>
    /// <param name="expected">The round-trip text of its value.</param>
    [TestMethod]
    [DataRow("2025-04-01", TomlTokenType.LocalDate, "2025-04-01", DisplayName = "date")]
    [DataRow("2024-02-29", TomlTokenType.LocalDate, "2024-02-29", DisplayName = "leap day")]
    [DataRow("0001-01-01", TomlTokenType.LocalDate, "0001-01-01", DisplayName = "first date")]
    [DataRow("9999-12-31", TomlTokenType.LocalDate, "9999-12-31", DisplayName = "last date")]
    [DataRow("2025-04-01T09:30:15", TomlTokenType.LocalDateTime, "2025-04-01T09:30:15.0000000", DisplayName = "local date-time")]
    [DataRow("2025-04-01t09:30:15", TomlTokenType.LocalDateTime, "2025-04-01T09:30:15.0000000", DisplayName = "lower-case separator")]
    [DataRow("2025-04-01 09:30:15", TomlTokenType.LocalDateTime, "2025-04-01T09:30:15.0000000", DisplayName = "space separator")]
    [DataRow("2025-04-01T00:00:00", TomlTokenType.LocalDateTime, "2025-04-01T00:00:00.0000000", DisplayName = "midnight")]
    [DataRow("2025-04-01T23:59:59", TomlTokenType.LocalDateTime, "2025-04-01T23:59:59.0000000", DisplayName = "last second")]
    [DataRow("2025-04-01T09:30:15.1", TomlTokenType.LocalDateTime, "2025-04-01T09:30:15.1000000", DisplayName = "one fraction digit")]
    [DataRow("2025-04-01T09:30:15.1234567", TomlTokenType.LocalDateTime, "2025-04-01T09:30:15.1234567", DisplayName = "seven fraction digits")]
    [DataRow("2025-04-01T09:30:15.12345678", TomlTokenType.LocalDateTime, "2025-04-01T09:30:15.1234567", DisplayName = "eight fraction digits")]
    [DataRow("2025-04-01T09:30:15.999999999", TomlTokenType.LocalDateTime, "2025-04-01T09:30:15.9999999", DisplayName = "nine fraction digits")]
    [DataRow("2025-04-01T09:30:15Z", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.0000000+00:00", DisplayName = "UTC")]
    [DataRow("2025-04-01t09:30:15z", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.0000000+00:00", DisplayName = "lower-case UTC")]
    [DataRow("2025-04-01T09:30:15+10:00", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.0000000+10:00", DisplayName = "positive offset")]
    [DataRow("2025-04-01T09:30:15-03:30", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.0000000-03:30", DisplayName = "negative offset")]
    [DataRow("2025-04-01T09:30:15-00:00", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.0000000+00:00", DisplayName = "negative zero offset")]
    [DataRow("2025-04-01T09:30:15+14:00", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.0000000+14:00", DisplayName = "largest offset")]
    [DataRow("2025-04-01T09:30:15-14:00", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.0000000-14:00", DisplayName = "smallest offset")]
    [DataRow("2025-04-01 09:30:15.5+10:00", TomlTokenType.OffsetDateTime, "2025-04-01T09:30:15.5000000+10:00", DisplayName = "space, fraction and offset")]
    [DataRow("0001-01-01T00:00:00Z", TomlTokenType.OffsetDateTime, "0001-01-01T00:00:00.0000000+00:00", DisplayName = "first instant")]
    [DataRow("0001-01-01T00:00:00-00:01", TomlTokenType.OffsetDateTime, "0001-01-01T00:00:00.0000000-00:01", DisplayName = "first instant behind UTC")]
    [DataRow("9999-12-31T23:59:59.9999999Z", TomlTokenType.OffsetDateTime, "9999-12-31T23:59:59.9999999+00:00", DisplayName = "last instant")]
    [DataRow("9999-12-31T23:59:59+00:01", TomlTokenType.OffsetDateTime, "9999-12-31T23:59:59.0000000+00:01", DisplayName = "last instant ahead of UTC")]
    public void Read_WhenDateTimeIsEitherSideOfTheOnePassRead_ShouldReadItsValue(string literal, TomlTokenType kind, string expected)
    {
        Utf8TomlReader reader = Create("a = " + literal + "\n");
        _ = reader.Read();

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(kind, reader.TokenType);
        string actual = kind switch
        {
            TomlTokenType.LocalDate => reader.GetDateOnly().ToString("o", CultureInfo.InvariantCulture),
            TomlTokenType.LocalDateTime => reader.GetDateTime().ToString("o", CultureInfo.InvariantCulture),
            _ => reader.GetDateTimeOffset().ToString("o", CultureInfo.InvariantCulture),
        };

        Assert.AreEqual(expected, actual);
        if (kind == TomlTokenType.LocalDateTime)
            Assert.AreEqual(DateTimeKind.Unspecified, reader.GetDateTime().Kind);

        Assert.AreEqual(literal, Encoding.UTF8.GetString(reader.ValueSpan));
        Assert.AreEqual(4, reader.TokenStartIndex);
        Assert.AreEqual(4 + literal.Length, reader.BytesConsumed);
    }

    /// <summary>
    /// Verifies that a date or date-time the one-pass read declines is rejected where, and with the message, the
    /// general read rejects it: a date that does not exist, a component out of its range, a leap second, an offset or
    /// an instant <see cref="DateTimeOffset" /> cannot hold, a fraction without digits, a short component, and a
    /// malformed offset.
    /// </summary>
    /// <param name="literal">The literal.</param>
    /// <param name="column">The expected 1-based column of the error.</param>
    /// <param name="leapSecond">Whether the error is the leap-second error rather than the malformed date-time error.</param>
    [TestMethod]
    [DataRow("2023-02-29", 15, false, DisplayName = "day after the last of February")]
    [DataRow("0000-01-01", 15, false, DisplayName = "year zero")]
    [DataRow("2025-13-01", 15, false, DisplayName = "month thirteen")]
    [DataRow("2025-00-10", 15, false, DisplayName = "month zero")]
    [DataRow("2025-04-32", 15, false, DisplayName = "day thirty-two")]
    [DataRow("2025-04-00", 15, false, DisplayName = "day zero")]
    [DataRow("2023-02-29T10:00:00Z", 25, false, DisplayName = "date-time on a day that does not exist")]
    [DataRow("2025-04-01T24:00:00", 24, false, DisplayName = "hour twenty-four")]
    [DataRow("2025-04-01T23:60:00", 24, false, DisplayName = "minute sixty")]
    [DataRow("2025-04-01T23:59:60Z", 25, true, DisplayName = "leap second")]
    [DataRow("2025-04-01T09:30:15+14:01", 30, false, DisplayName = "offset past fourteen hours")]
    [DataRow("2025-04-01T09:30:15+23:59", 30, false, DisplayName = "offset of nearly a day")]
    [DataRow("2025-04-01T09:30:15+24:00", 30, false, DisplayName = "offset hour twenty-four")]
    [DataRow("0001-01-01T00:00:00+00:01", 30, false, DisplayName = "instant before the first")]
    [DataRow("9999-12-31T23:59:59-00:01", 30, false, DisplayName = "instant after the last")]
    [DataRow("2025-04-01T09:30:15.Z", 25, false, DisplayName = "fraction without digits")]
    [DataRow("2025-04-01T9:30:15", 16, false, DisplayName = "one-digit hour")]
    [DataRow("2025-4-01", 10, false, DisplayName = "one-digit month")]
    [DataRow("2025-04-01T09:30:15+1:00", 25, false, DisplayName = "one-digit offset hour")]
    [DataRow("2025-04-01T09:30:15+10:0", 28, false, DisplayName = "one-digit offset minute")]
    [DataRow("2025-04-01T09:30:15+10-00", 27, false, DisplayName = "offset without a colon")]
    public void Read_WhenDateTimeIsDeclinedByTheOnePassRead_ShouldThrowWhereTheGeneralReadThrows(string literal, int column, bool leapSecond)
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader reader = Create("a = " + literal + "\n");
            while (reader.Read())
            {
            }
        });

        Assert.AreEqual(leapSecond ? TomlResourceStrings.Format_Invalid_TomlLeapSecond : TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, ex.Message);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
        Assert.AreEqual(column - 1, ex.Offset);
    }

    /// <summary>
    /// Verifies that a time without seconds, which the one-pass read declines, is rejected under TOML v1.0.0 and read
    /// under TOML v1.1.0, as the general read reads it.
    /// </summary>
    [TestMethod]
    public void Read_WhenDateTimeHasNoSeconds_ShouldFollowTheSpecVersion()
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader strict = Create("a = 2025-04-01T09:30Z\n");
            while (strict.Read())
            {
            }
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlSecondsRequired, ex.Message);
        Assert.AreEqual(21, ex.ColumnNumber);

        Utf8TomlReader reader = Create("a = 2025-04-01T09:30Z\n", TomlSpecVersion.V1_1);
        _ = reader.Read();
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(TomlTokenType.OffsetDateTime, reader.TokenType);
        Assert.AreEqual(new DateTimeOffset(2025, 4, 1, 9, 30, 0, TimeSpan.Zero), reader.GetDateTimeOffset());
    }

    /// <summary>
    /// Verifies that a date followed by a space that does not begin a time reads as a date, leaving the space and what
    /// follows it to the next token, as the general read does.
    /// </summary>
    [TestMethod]
    public void Read_WhenDateIsFollowedByASpaceAndNoTime_ShouldReadTheDateAndRejectTheRest()
    {
        Utf8TomlReader reader = Create("a = 2025-04-01 x\n");
        _ = reader.Read();
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(TomlTokenType.LocalDate, reader.TokenType);
        Assert.AreEqual(new DateOnly(2025, 4, 1), reader.GetDateOnly());

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader rest = Create("a = 2025-04-01 x\n");
            while (rest.Read())
            {
            }
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlExpectedNewline, ex.Message);
        Assert.AreEqual(16, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that a date or date-time that reaches the end of a block that is not final is left for the next block,
    /// which may continue it, and that the reader resumed with the rest reads the whole value.
    /// </summary>
    /// <param name="head">The part of the value in the first block.</param>
    /// <param name="tail">The rest of the value, in the next block.</param>
    /// <param name="expected">The round-trip text of the whole value, which is an offset date-time.</param>
    [TestMethod]
    [DataRow("2025-04-01", "T09:30:15Z\n", "2025-04-01T09:30:15.0000000+00:00", DisplayName = "after the date")]
    [DataRow("2025-04-01 ", "09:30:15Z\n", "2025-04-01T09:30:15.0000000+00:00", DisplayName = "after the space")]
    [DataRow("2025-04-01T09:30:15", "+10:00\n", "2025-04-01T09:30:15.0000000+10:00", DisplayName = "after the seconds")]
    [DataRow("2025-04-01T09:30:15.12", "5Z\n", "2025-04-01T09:30:15.1250000+00:00", DisplayName = "in the fraction")]
    public void Read_WhenDateTimeReachesTheEndOfANonFinalBlock_ShouldWaitForTheNextBlock(string head, string tail, string expected)
    {
        byte[] first = Encoding.UTF8.GetBytes("a = " + head);
        var reader = new Utf8TomlReader(first, isFinalBlock: false, new TomlReaderState());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(TomlTokenType.Key, reader.TokenType);

        Assert.IsFalse(reader.Read());
        Assert.AreEqual(3, reader.BytesConsumed);

        byte[] rest = [.. first[3..], .. Encoding.UTF8.GetBytes(tail)];
        var next = new Utf8TomlReader(rest, isFinalBlock: true, reader.CurrentState);
        Assert.IsTrue(next.Read());
        Assert.AreEqual(TomlTokenType.OffsetDateTime, next.TokenType);
        Assert.AreEqual(expected, next.GetDateTimeOffset().ToString("o", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Verifies that seeded date-times with offsets, every component drawn across and beyond its range, read as the
    /// <see cref="DateTimeOffset" /> their components make, or are rejected where that value cannot be made.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenDateTimeIsSeeded_ShouldReadTheValueItsComponentsMake()
    {
        var random = new Random(20261130);
        for (int i = 0; i < 20_000; i++)
        {
            int year = random.Next(4) == 0 ? random.Next(0, 3) * 9999 / 2 : random.Next(1, 10_000);
            int month = random.Next(0, 14);
            int day = random.Next(0, 33);
            int hour = random.Next(0, 25);
            int minute = random.Next(0, 61);
            int second = random.Next(0, 61);
            int offset = random.Next(-24 * 60, (24 * 60) + 1);
            string fraction = random.Next(3) == 0 ? "." + random.NextInt64(0, 10_000_000_000).ToString(CultureInfo.InvariantCulture) : string.Empty;
            string zone = random.Next(4) == 0 ? "Z" : (offset < 0 ? "-" : "+") + (Math.Abs(offset) / 60).ToString("D2", CultureInfo.InvariantCulture) + ":" + (Math.Abs(offset) % 60).ToString("D2", CultureInfo.InvariantCulture);
            string literal = string.Create(CultureInfo.InvariantCulture, $"{year:D4}-{month:D2}-{day:D2}T{hour:D2}:{minute:D2}:{second:D2}{fraction}{zone}");

            DateTimeOffset? expected = null;
            try
            {
                long fractionTicks = 0;
                for (int d = 0; d < 7; d++)
                    fractionTicks = (fractionTicks * 10) + (d + 1 < fraction.Length ? fraction[d + 1] - '0' : 0);

                if (second < 60)
                {
                    var local = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
                    expected = new DateTimeOffset(local.AddTicks(fractionTicks), zone == "Z" ? TimeSpan.Zero : TimeSpan.FromMinutes(offset));
                }
            }
            catch (ArgumentException)
            {
                expected = null;
            }

            Utf8TomlReader reader = Create("a = " + literal + "\n");
            _ = reader.Read();
            if (expected is null)
            {
                bool threw = false;
                try
                {
                    _ = reader.Read();
                }
                catch (TomlFormatException)
                {
                    threw = true;
                }

                Assert.IsTrue(threw, literal);
                continue;
            }

            Assert.IsTrue(reader.Read(), literal);
            Assert.AreEqual(TomlTokenType.OffsetDateTime, reader.TokenType, literal);
            Assert.AreEqual(expected.Value.Ticks, reader.GetDateTimeOffset().Ticks, literal);
            Assert.AreEqual(expected.Value.Offset, reader.GetDateTimeOffset().Offset, literal);
        }
    }
}
