// ---------------------------------------------------------------------------------------------------------------
// <copyright file="RoundTripDateTimeParser.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

#if YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#else
namespace Bodu.Text.Serialization;
#endif

/// <summary>
/// Reads the round-trip text of a <see cref="DateTime" /> or a <see cref="DateTimeOffset" />, as the <c>O</c> format
/// writes it, from UTF-8 bytes or from characters, giving exactly the value the invariant culture's lenient parser
/// gives with <see cref="DateTimeStyles.RoundtripKind" />, or declining the text.
/// </summary>
/// <remarks>
/// <para>
/// The parser reads <c>yyyy-MM-ddTHH:mm:ss</c>, then an optional fraction of a second of one to seven digits, then
/// <c>Z</c>, an offset <c>+hh:mm</c> or <c>-hh:mm</c>, or nothing. For such text it gives the ticks, the kind and the
/// offset that <see cref="DateTime.Parse(string, IFormatProvider?, DateTimeStyles)" /> and
/// <see cref="DateTimeOffset.Parse(string, IFormatProvider?, DateTimeStyles)" /> give with the invariant culture and
/// <see cref="DateTimeStyles.RoundtripKind" />. It declines any other text, and the caller then parses the text as it
/// always has, so a decline is never a failure, and a text either parser rejects is always declined.
/// </para>
/// <para>
/// It also declines every text whose value the lenient parser takes from the machine's time zone: a
/// <see cref="DateTime" /> with an offset, which that parser converts to local time, and a
/// <see cref="DateTimeOffset" /> without one, which takes the local offset. And it declines the years 1 and 9999,
/// within a day of the ends of the calendar, so that no offset can carry an instant past them; a second of 60; a
/// fraction of more than seven digits; an offset beyond 14 hours or with 60 minutes or more; a small <c>t</c> or
/// <c>z</c>; and a space in place of the <c>T</c>, all of which the lenient parser reads, or rejects, its own way.
/// </para>
/// </remarks>
internal static class RoundTripDateTimeParser
{
    /// <summary>The length of <c>yyyy-MM-ddTHH:mm:ss</c>, the shortest text read.</summary>
    private const int MinLength = 19;

    /// <summary>The length of the longest text read: <c>yyyy-MM-ddTHH:mm:ss.fffffff+hh:mm</c>.</summary>
    private const int MaxLength = 33;

    /// <summary>The most digits of a fraction of a second, one per tick.</summary>
    private const int MaxFractionDigits = 7;

    /// <summary>The smallest year read; year 1 holds instants that an offset could carry before the calendar starts.</summary>
    private const int MinYear = 2;

    /// <summary>The largest year read; year 9999 holds instants that an offset could carry past the calendar's end.</summary>
    private const int MaxYear = 9998;

    /// <summary>The largest offset read, in minutes: 14 hours, the largest a <see cref="DateTimeOffset" /> holds.</summary>
    private const int MaxOffsetMinutes = 14 * 60;

    /// <summary>
    /// Attempts to read the round-trip text of a <see cref="DateTime" /> from UTF-8 bytes.
    /// </summary>
    /// <param name="utf8">The UTF-8 text.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the value the lenient parser gives the text; otherwise
    /// <see langword="default" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the text is the round-trip text of a value with no offset; otherwise
    /// <see langword="false" />, and the caller parses the text as it always has.
    /// </returns>
    internal static bool TryParseDateTime(ReadOnlySpan<byte> utf8, out DateTime value) =>
        TryParseDateTimeCore(utf8, out value);

    /// <summary>
    /// Attempts to read the round-trip text of a <see cref="DateTime" /> from characters.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the value the lenient parser gives the text; otherwise
    /// <see langword="default" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the text is the round-trip text of a value with no offset; otherwise
    /// <see langword="false" />, and the caller parses the text as it always has.
    /// </returns>
    internal static bool TryParseDateTime(ReadOnlySpan<char> text, out DateTime value) =>
        TryParseDateTimeCore(text, out value);

    /// <summary>
    /// Attempts to read the round-trip text of a <see cref="DateTimeOffset" /> from UTF-8 bytes.
    /// </summary>
    /// <param name="utf8">The UTF-8 text.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the value the lenient parser gives the text; otherwise
    /// <see langword="default" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the text is the round-trip text of a value with <c>Z</c> or an offset; otherwise
    /// <see langword="false" />, and the caller parses the text as it always has.
    /// </returns>
    internal static bool TryParseDateTimeOffset(ReadOnlySpan<byte> utf8, out DateTimeOffset value) =>
        TryParseDateTimeOffsetCore(utf8, out value);

    /// <summary>
    /// Attempts to read the round-trip text of a <see cref="DateTimeOffset" /> from characters.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the value the lenient parser gives the text; otherwise
    /// <see langword="default" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the text is the round-trip text of a value with <c>Z</c> or an offset; otherwise
    /// <see langword="false" />, and the caller parses the text as it always has.
    /// </returns>
    internal static bool TryParseDateTimeOffset(ReadOnlySpan<char> text, out DateTimeOffset value) =>
        TryParseDateTimeOffsetCore(text, out value);

    /// <summary>
    /// Attempts to read the round-trip text of a <see cref="DateTime" /> with no offset.
    /// </summary>
    /// <typeparam name="TChar">
    /// The code unit: <see cref="byte" /> for UTF-8, <see cref="char" /> for UTF-16.
    /// </typeparam>
    /// <param name="text">The text.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the value; otherwise <see langword="default" />.
    /// </param>
    /// <returns><see langword="true" /> when the text was read; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// The lenient parser gives text without a zone the kind <see cref="DateTimeKind.Unspecified" />, and text with
    /// <c>Z</c> the kind <see cref="DateTimeKind.Utc" />, with the clock time as written; it converts text with an
    /// offset to the machine's local time, so that text is declined.
    /// </remarks>
    private static bool TryParseDateTimeCore<TChar>(ReadOnlySpan<TChar> text, out DateTime value)
        where TChar : unmanaged, IBinaryInteger<TChar>
    {
        if (TryRead(text, out long ticks, out DateTimeKind kind, out _) && kind != DateTimeKind.Local)
        {
            value = new DateTime(ticks, kind);
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Attempts to read the round-trip text of a <see cref="DateTimeOffset" /> with <c>Z</c> or an offset.
    /// </summary>
    /// <typeparam name="TChar">
    /// The code unit: <see cref="byte" /> for UTF-8, <see cref="char" /> for UTF-16.
    /// </typeparam>
    /// <param name="text">The text.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the value; otherwise <see langword="default" />.
    /// </param>
    /// <returns><see langword="true" /> when the text was read; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// The lenient parser gives text with <c>Z</c> the offset zero and text with an offset that offset, with the clock
    /// time as written; it gives text without a zone the machine's local offset, so that text is declined.
    /// </remarks>
    private static bool TryParseDateTimeOffsetCore<TChar>(ReadOnlySpan<TChar> text, out DateTimeOffset value)
        where TChar : unmanaged, IBinaryInteger<TChar>
    {
        if (TryRead(text, out long ticks, out DateTimeKind kind, out int offsetMinutes) && kind != DateTimeKind.Unspecified)
        {
            value = new DateTimeOffset(ticks, new TimeSpan(offsetMinutes * TimeSpan.TicksPerMinute));
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Reads a round-trip text into its clock time and its zone.
    /// </summary>
    /// <typeparam name="TChar">
    /// The code unit: <see cref="byte" /> for UTF-8, <see cref="char" /> for UTF-16.
    /// </typeparam>
    /// <param name="text">The text.</param>
    /// <param name="clockTicks">
    /// When this method returns <see langword="true" />, the ticks of the clock time written.
    /// </param>
    /// <param name="kind">
    /// When this method returns <see langword="true" />, the zone written: <see cref="DateTimeKind.Unspecified" /> for
    /// none, <see cref="DateTimeKind.Utc" /> for <c>Z</c>, and <see cref="DateTimeKind.Local" /> for an offset, the
    /// kinds the lenient parser gives a <see cref="DateTime" /> read from each.
    /// </param>
    /// <param name="offsetMinutes">
    /// When this method returns <see langword="true" /> and <paramref name="kind" /> is
    /// <see cref="DateTimeKind.Local" />, the offset in minutes; otherwise zero.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the text has the shape read and its fields are in range; otherwise
    /// <see langword="false" />.
    /// </returns>
    private static bool TryRead<TChar>(ReadOnlySpan<TChar> text, out long clockTicks, out DateTimeKind kind, out int offsetMinutes)
        where TChar : unmanaged, IBinaryInteger<TChar>
    {
        clockTicks = 0;
        kind = DateTimeKind.Unspecified;
        offsetMinutes = 0;

        if ((uint)(text.Length - MinLength) > MaxLength - MinLength)
            return false;

        if (!TryReadDigits(text, 0, 4, out int year) || !Is(text[4], '-')
            || !TryReadDigits(text, 5, 2, out int month) || !Is(text[7], '-')
            || !TryReadDigits(text, 8, 2, out int day) || !Is(text[10], 'T')
            || !TryReadDigits(text, 11, 2, out int hour) || !Is(text[13], ':')
            || !TryReadDigits(text, 14, 2, out int minute) || !Is(text[16], ':')
            || !TryReadDigits(text, 17, 2, out int second))
        {
            return false;
        }

        if (year < MinYear || year > MaxYear || (uint)(month - 1) > 11 || day == 0 || day > DateTime.DaysInMonth(year, month)
            || hour > 23 || minute > 59 || second > 59)
        {
            return false;
        }

        int index = MinLength;
        long fraction = 0;
        if (index < text.Length && Is(text[index], '.'))
        {
            int digits = 0;
            uint digit;
            while (++index < text.Length && (digit = Digit(text[index])) <= 9)
            {
                if (++digits > MaxFractionDigits)
                    return false;

                fraction = (fraction * 10) + digit;
            }

            if (digits == 0)
                return false;

            // A fraction of fewer than seven digits is scaled to ticks, one digit to the tick.
            for (; digits < MaxFractionDigits; digits++)
                fraction *= 10;
        }

        if (index < text.Length)
        {
            uint zone = uint.CreateTruncating(text[index]);
            if (zone == 'Z' && index + 1 == text.Length)
            {
                kind = DateTimeKind.Utc;
            }
            else if ((zone == '+' || zone == '-') && index + 6 == text.Length
                && TryReadDigits(text, index + 1, 2, out int offsetHours) && Is(text[index + 3], ':')
                && TryReadDigits(text, index + 4, 2, out int offsetMinutesOfHour)
                && offsetMinutesOfHour < 60 && (offsetHours * 60) + offsetMinutesOfHour <= MaxOffsetMinutes)
            {
                kind = DateTimeKind.Local;
                offsetMinutes = (offsetHours * 60) + offsetMinutesOfHour;
                if (zone == '-')
                    offsetMinutes = -offsetMinutes;
            }
            else
            {
                return false;
            }
        }

        clockTicks = new DateTime(year, month, day, hour, minute, second).Ticks + fraction;
        return true;
    }

    /// <summary>
    /// Reads a run of decimal digits.
    /// </summary>
    /// <typeparam name="TChar">The type of the code unit: <see cref="byte" /> or <see cref="char" />.</typeparam>
    /// <param name="text">
    /// The text, which holds at least <paramref name="start" /> plus <paramref name="count" /> code units.
    /// </param>
    /// <param name="start">The index of the first digit.</param>
    /// <param name="count">The number of digits.</param>
    /// <param name="value">When this method returns <see langword="true" />, the number the digits write.</param>
    /// <returns>
    /// <see langword="true" /> when every code unit of the run is an ASCII digit; otherwise <see langword="false" />.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryReadDigits<TChar>(ReadOnlySpan<TChar> text, int start, int count, out int value)
        where TChar : unmanaged, IBinaryInteger<TChar>
    {
        value = 0;
        for (int i = start; i < start + count; i++)
        {
            uint digit = Digit(text[i]);
            if (digit > 9)
                return false;

            value = (value * 10) + (int)digit;
        }

        return true;
    }

    /// <summary>
    /// Gets the value of a code unit as an ASCII digit.
    /// </summary>
    /// <typeparam name="TChar">The type of the code unit: <see cref="byte" /> or <see cref="char" />.</typeparam>
    /// <param name="value">The code unit.</param>
    /// <returns>
    /// The digit's value, from zero to nine, or a larger number when the code unit is not an ASCII digit.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Digit<TChar>(TChar value)
        where TChar : unmanaged, IBinaryInteger<TChar> =>
        uint.CreateTruncating(value) - '0';

    /// <summary>
    /// Determines whether a code unit is a given ASCII character.
    /// </summary>
    /// <typeparam name="TChar">The type of the code unit: <see cref="byte" /> or <see cref="char" />.</typeparam>
    /// <param name="value">The code unit.</param>
    /// <param name="ascii">The ASCII character.</param>
    /// <returns>
    /// <see langword="true" /> when the code unit is <paramref name="ascii" />; otherwise <see langword="false" />.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Is<TChar>(TChar value, char ascii)
        where TChar : unmanaged, IBinaryInteger<TChar> =>
        uint.CreateTruncating(value) == ascii;
}
