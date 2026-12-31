// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReader.DateTimes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Reader;

public ref partial struct Utf8TomlReader
{
    /// <summary>The number of bytes of a full date, <c>YYYY-MM-DD</c>.</summary>
    private const int FullDateLength = 10;

    /// <summary>The offset of the month in a full date.</summary>
    private const int MonthStart = 5;

    /// <summary>The offset of the day in a full date.</summary>
    private const int DayStart = 8;

    /// <summary>The offset of the time in a date-time, after the date and the separator.</summary>
    private const int TimeStart = FullDateLength + 1;

    /// <summary>The offset of the minute in a time.</summary>
    private const int MinuteStart = 3;

    /// <summary>The offset of the second in a time.</summary>
    private const int SecondStart = 6;

    /// <summary>The number of bytes of a time with seconds, <c>HH:MM:SS</c>.</summary>
    private const int FullTimeLength = 8;

    /// <summary>The number of bytes of a numeric time-zone offset, <c>+HH:MM</c> or <c>-HH:MM</c>.</summary>
    private const int NumericOffsetLength = 6;

    /// <summary>The largest UTC offset, in minutes, that <see cref="DateTimeOffset" /> accepts: fourteen hours.</summary>
    private const int MaxOffsetMinutes = 14 * 60;

    /// <summary>
    /// Scans a date or date-time value beginning with a four-digit year, caching the decoded value as a local date,
    /// local date-time, or offset date-time.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the value was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    /// <remarks>
    /// The commonest spellings are read in one pass by <see cref="TryScanPlainDateTime" />; every other value is read
    /// here, from the token's start, with its errors and positions.
    /// </remarks>
    private bool TryScanDateTime()
    {
        if (TryScanPlainDateTime())
            return true;

        if (!TryReadDateDigits(4, out int year) || !TryExpectDateByte((byte)'-')
            || !TryReadDateDigits(2, out int month) || !TryExpectDateByte((byte)'-')
            || !TryReadDateDigits(2, out int day))
        {
            return false;
        }

        // At the end of a non-final buffer the date may still grow into a date-time.
        if (Eof && !_isFinalBlock)
            return NeedMoreData();

        bool hasTime = false;
        if (!Eof && (Current == (byte)'T' || Current == (byte)'t'))
        {
            hasTime = true;
            Advance();
        }
        else if (!Eof && Current == (byte)' ')
        {
            if (IsDigit(Peek(1)) && IsDigit(Peek(2)) && Peek(3) == (byte)':')
            {
                hasTime = true;
                Advance();
            }
            else if (!_isFinalBlock && _pos + 4 > _source.Length && MatchesSpaceTimePrefix())
            {
                return NeedMoreData();
            }
        }

        if (!hasTime)
        {
            _dateOnlyValue = MakeDate(year, month, day);
            _tokenType = TomlTokenType.LocalDate;
            SetValueSpan(_tokenStart, _pos - _tokenStart);
            return true;
        }

        if (!TryReadPartialTime(out (int Hour, int Minute, int Second, long FractionTicks) time))
            return false;

        // At the end of a non-final buffer the local date-time may still grow an offset.
        if (Eof && !_isFinalBlock)
            return NeedMoreData();

        if (!Eof && (Current == (byte)'Z' || Current == (byte)'z' || Current == (byte)'+' || Current == (byte)'-'))
        {
            int offsetStart = _pos - _tokenStart;
            if (!TryReadTimeOffset(out TimeSpan offset))
                return false;

            DateTime local = MakeDateTime(year, month, day, time.Hour, time.Minute, time.Second, time.FractionTicks);
            try
            {
                _dateTimeOffsetValue = new DateTimeOffset(local, offset);
            }
            catch (ArgumentException)
            {
                // Either the offset is past fourteen hours, or the instant it gives is outside the calendar.
                bool isOffsetOutOfRange = Math.Abs(offset.Ticks) > MaxOffsetMinutes * TimeSpan.TicksPerMinute;
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, isOffsetOutOfRange ? offsetStart : 0);
            }

            _tokenType = TomlTokenType.OffsetDateTime;
        }
        else
        {
            _dateTimeValue = MakeDateTime(year, month, day, time.Hour, time.Minute, time.Second, time.FractionTicks);
            _tokenType = TomlTokenType.LocalDateTime;
        }

        SetValueSpan(_tokenStart, _pos - _tokenStart);
        return true;
    }

    /// <summary>
    /// Scans the commonest date and date-time spellings in one pass - a full date, alone or followed by a time with
    /// seconds, an optional fraction and an optional offset - leaving every other value to the general scan.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the token was such a value and has been read; <see langword="false" />, with the
    /// reader unchanged, when the general scan must read it.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The value is <c>YYYY-MM-DD</c>, then, where the general scan reads a time, a <c>T</c>, a <c>t</c> or a space and
    /// <c>HH:MM:SS</c>, an optional fraction of at least one digit, and an optional <c>Z</c>, <c>z</c>, or
    /// <c>+HH:MM</c> or <c>-HH:MM</c>. It is read only when every component is in range: the date exists, the time is
    /// not a leap second, and an offset date-time's offset and its instant in UTC are ones
    /// <see cref="DateTimeOffset" /> holds. It then ends where the general scan ends it and holds the value the general
    /// scan builds from the same components: the ticks of the date and the time, the fraction's first seven digits, and
    /// the offset in whole minutes.
    /// </para>
    /// <para>
    /// Every other token - a malformed or out-of-range component, a time without seconds, a value that reaches the end
    /// of a block that is not final, or a space whose meaning needs more bytes - is declined, and the general scan
    /// reads it from the token's start with its errors and positions.
    /// </para>
    /// </remarks>
    private bool TryScanPlainDateTime()
    {
        ReadOnlySpan<byte> source = _source;
        int pos = _pos;
        if (source.Length - pos < FullDateLength)
            return false;

        int century = ReadTwoDigits(source, pos);
        int yearOfCentury = ReadTwoDigits(source, pos + 2);
        int month = ReadTwoDigits(source, pos + 5);
        int day = ReadTwoDigits(source, pos + 8);
        if ((century | yearOfCentury | month | day) < 0 || source[pos + 4] != (byte)'-' || source[pos + 7] != (byte)'-')
            return false;

        int year = (century * 100) + yearOfCentury;
        if (year == 0 || month == 0 || month > 12 || day == 0 || day > DateTime.DaysInMonth(year, month))
            return false;

        pos += FullDateLength;
        bool hasTime;
        if ((uint)pos < (uint)source.Length)
        {
            byte separator = source[pos];
            if (separator == (byte)' ')
            {
                if (source.Length - pos < 4)
                    return false;

                hasTime = IsDigit(source[pos + 1]) && IsDigit(source[pos + 2]) && source[pos + 3] == (byte)':';
            }
            else
            {
                hasTime = separator == (byte)'T' || separator == (byte)'t';
            }
        }
        else if (!_isFinalBlock)
        {
            return false;
        }
        else
        {
            hasTime = false;
        }

        if (!hasTime)
        {
            _dateOnlyValue = new DateOnly(year, month, day);
            _tokenType = TomlTokenType.LocalDate;
            _pos = pos;
            SetValueSpan(_tokenStart, pos - _tokenStart);
            return true;
        }

        pos++;
        if (source.Length - pos < FullTimeLength)
            return false;

        int hour = ReadTwoDigits(source, pos);
        int minute = ReadTwoDigits(source, pos + 3);
        int second = ReadTwoDigits(source, pos + 6);
        if ((hour | minute | second) < 0 || source[pos + 2] != (byte)':' || source[pos + 5] != (byte)':' || hour > 23 || minute > 59 || second > 59)
            return false;

        pos += FullTimeLength;
        long fractionTicks = 0;
        if ((uint)pos < (uint)source.Length && source[pos] == (byte)'.')
        {
            int digits = ++pos;
            while ((uint)pos < (uint)source.Length && IsDigit(source[pos]))
                pos++;

            if (pos == digits)
                return false;

            for (int i = 0; i < 7; i++)
                fractionTicks = (fractionTicks * 10) + (digits + i < pos ? source[digits + i] - (byte)'0' : 0);
        }

        if ((uint)pos >= (uint)source.Length && !_isFinalBlock)
            return false;

        long ticks = (new DateOnly(year, month, day).DayNumber * TimeSpan.TicksPerDay)
            + ((((hour * 3600L) + (minute * 60L) + second) * TicksPerSecond) + fractionTicks);

        int offsetMinutes;
        if ((uint)pos < (uint)source.Length && (source[pos] == (byte)'Z' || source[pos] == (byte)'z'))
        {
            offsetMinutes = 0;
            pos++;
        }
        else if ((uint)pos < (uint)source.Length && (source[pos] == (byte)'+' || source[pos] == (byte)'-'))
        {
            if (source.Length - pos < NumericOffsetLength)
                return false;

            int offsetHours = ReadTwoDigits(source, pos + 1);
            int offsetMinutesOfHour = ReadTwoDigits(source, pos + 4);
            if ((offsetHours | offsetMinutesOfHour) < 0 || source[pos + 3] != (byte)':' || offsetHours > 23 || offsetMinutesOfHour > 59)
                return false;

            offsetMinutes = (offsetHours * 60) + offsetMinutesOfHour;
            if (source[pos] == (byte)'-')
                offsetMinutes = -offsetMinutes;

            pos += NumericOffsetLength;
        }
        else
        {
            _dateTimeValue = new DateTime(ticks, DateTimeKind.Unspecified);
            _tokenType = TomlTokenType.LocalDateTime;
            _pos = pos;
            SetValueSpan(_tokenStart, pos - _tokenStart);
            return true;
        }

        long utcTicks = ticks - (offsetMinutes * TimeSpan.TicksPerMinute);
        if (offsetMinutes < -MaxOffsetMinutes || offsetMinutes > MaxOffsetMinutes || utcTicks < 0 || utcTicks > DateTime.MaxValue.Ticks)
            return false;

        _dateTimeOffsetValue = new DateTimeOffset(ticks, new TimeSpan(offsetMinutes * TimeSpan.TicksPerMinute));
        _tokenType = TomlTokenType.OffsetDateTime;
        _pos = pos;
        SetValueSpan(_tokenStart, pos - _tokenStart);
        return true;
    }

    /// <summary>
    /// Reads the value of two decimal digits.
    /// </summary>
    /// <param name="source">The source, which holds at least two bytes at <paramref name="pos" />.</param>
    /// <param name="pos">The offset of the first digit.</param>
    /// <returns>The value, from 0 to 99, or a negative number when either byte is not a digit.</returns>
    private static int ReadTwoDigits(ReadOnlySpan<byte> source, int pos)
    {
        uint tens = (uint)(source[pos] - (byte)'0');
        uint units = (uint)(source[pos + 1] - (byte)'0');
        return tens <= 9 && units <= 9 ? (int)((tens * 10) + units) : -1;
    }

    /// <summary>
    /// Indicates whether the bytes after the space at the cursor are a truncated prefix of the <c>DD:</c> time-of-day
    /// pattern, so the date/date-time decision needs more data.
    /// </summary>
    /// <returns><see langword="true" /> when every available byte matches the pattern.</returns>
    private readonly bool MatchesSpaceTimePrefix()
    {
        for (int i = 1; i <= 3 && _pos + i < _source.Length; i++)
        {
            byte b = _source[_pos + i];
            if (i < 3 ? !IsDigit(b) : b != (byte)':')
                return false;
        }

        return true;
    }

    /// <summary>
    /// Scans a bare local-time value beginning with a two-digit hour, caching the decoded value.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the value was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    private bool TryScanLocalTime()
    {
        if (!TryReadPartialTime(out (int Hour, int Minute, int Second, long FractionTicks) time))
            return false;

        _timeOnlyValue = MakeTime(0, time.Hour, time.Minute, time.Second, time.FractionTicks);
        _tokenType = TomlTokenType.LocalTime;
        SetValueSpan(_tokenStart, _pos - _tokenStart);
        return true;
    }

    /// <summary>
    /// Reads the <c>HH:MM[:SS[.fraction]]</c> portion of a time value.
    /// </summary>
    /// <param name="time">The hour, minute, second, and fractional ticks.</param>
    /// <returns>
    /// <see langword="true" /> when the time was read; <see langword="false" /> when more data is required.
    /// </returns>
    private bool TryReadPartialTime(out (int Hour, int Minute, int Second, long FractionTicks) time)
    {
        time = default;
        if (!TryReadDateDigits(2, out int hour) || !TryExpectDateByte((byte)':') || !TryReadDateDigits(2, out int minute))
            return false;

        // At the end of a non-final buffer the seconds component may follow in the next block.
        if (Eof && !_isFinalBlock)
            return NeedMoreData();

        int second = 0;
        long fractionTicks = 0;
        if (!Eof && Current == (byte)':')
        {
            Advance();
            if (!TryReadDateDigits(2, out second))
                return false;

            // At the end of a non-final buffer a fractional part may follow in the next block.
            if (Eof && !_isFinalBlock)
                return NeedMoreData();

            if (!Eof && Current == (byte)'.')
            {
                Advance();
                if (!TryReadFractionTicks(out fractionTicks))
                    return false;
            }
        }
        else if (_specVersion != TomlSpecVersion.V1_1)
        {
            // Optional seconds were introduced in TOML v1.1.0; v1.0 requires HH:MM:SS.
            throw Error(TomlResourceStrings.Format_Invalid_TomlSecondsRequired);
        }

        time = (hour, minute, second, fractionTicks);
        return true;
    }

    /// <summary>
    /// Reads the fractional-seconds digits and converts them to ticks, truncating beyond 100-nanosecond precision.
    /// </summary>
    /// <param name="ticks">The fractional-second value in ticks.</param>
    /// <returns>
    /// <see langword="true" /> when the digits were read; <see langword="false" /> when more data is required.
    /// </returns>
    private bool TryReadFractionTicks(out long ticks)
    {
        ticks = 0;
        int start = _pos;
        while (!Eof && IsDigit(Current))
            Advance();

        // A digit run reaching the end of a non-final buffer may still grow.
        if (Eof && !_isFinalBlock)
            return NeedMoreData();

        if (_pos == start)
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime);

        ReadOnlySpan<byte> digits = _source[start.._pos];
        for (int i = 0; i < 7; i++)
            ticks = (ticks * 10) + (i < digits.Length ? digits[i] - (byte)'0' : 0);
        return true;
    }

    /// <summary>
    /// Reads a time-zone offset (<c>Z</c> or <c>±HH:MM</c>).
    /// </summary>
    /// <param name="offset">The offset.</param>
    /// <returns>
    /// <see langword="true" /> when the offset was read; <see langword="false" /> when more data is required.
    /// </returns>
    private bool TryReadTimeOffset(out TimeSpan offset)
    {
        offset = TimeSpan.Zero;
        if (Current == (byte)'Z' || Current == (byte)'z')
        {
            Advance();
            return true;
        }

        bool negative = Current == (byte)'-';
        int hoursStart = _pos - _tokenStart + 1;
        Advance();
        if (!TryReadDateDigits(2, out int hours) || !TryExpectDateByte((byte)':') || !TryReadDateDigits(2, out int minutes))
            return false;

        if (hours > 23 || minutes > 59)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, hours > 23 ? hoursStart : hoursStart + MinuteStart);

        offset = new TimeSpan(hours, minutes, 0);
        if (negative)
            offset = -offset;
        return true;
    }

    /// <summary>
    /// Reads exactly <paramref name="count" /> decimal digits as part of a date-time value.
    /// </summary>
    /// <param name="count">The digit count.</param>
    /// <param name="value">The parsed integer.</param>
    /// <returns>
    /// <see langword="true" /> when the digits were read; <see langword="false" /> when more data is required.
    /// </returns>
    private bool TryReadDateDigits(int count, out int value)
    {
        value = 0;
        if (_pos + count > _source.Length && !_isFinalBlock)
            return NeedMoreData();

        for (int i = _pos; i < _pos + count; i++)
        {
            if (i >= _source.Length || !IsDigit(_source[i]))
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, i - _tokenStart);
            value = (value * 10) + (_source[i] - (byte)'0');
        }

        _pos += count;
        return true;
    }

    /// <summary>
    /// Consumes the expected separator byte within a date-time value.
    /// </summary>
    /// <param name="expected">The expected byte.</param>
    /// <returns>
    /// <see langword="true" /> when the byte was consumed; <see langword="false" /> when more data is required.
    /// </returns>
    private bool TryExpectDateByte(byte expected)
    {
        if (Eof)
        {
            if (!_isFinalBlock)
                return NeedMoreData();
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime);
        }

        if (Current != expected)
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime);
        Advance();
        return true;
    }

    /// <summary>
    /// Builds a <see cref="DateOnly" /> from the components of the date the value starts with.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month.</param>
    /// <param name="day">The day.</param>
    /// <returns>The date.</returns>
    private readonly DateOnly MakeDate(int year, int month, int day)
    {
        if (year == 0)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, 0);
        if (month is 0 or > 12)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, MonthStart);
        if (day == 0 || day > DateTime.DaysInMonth(year, month))
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, DayStart);

        return new DateOnly(year, month, day);
    }

    /// <summary>
    /// Builds a <see cref="TimeOnly" /> from its components.
    /// </summary>
    /// <param name="start">The offset of the time in the value.</param>
    /// <param name="hour">The hour.</param>
    /// <param name="minute">The minute.</param>
    /// <param name="second">The second.</param>
    /// <param name="fractionTicks">The fractional-second ticks.</param>
    /// <returns>The time.</returns>
    private readonly TimeOnly MakeTime(int start, int hour, int minute, int second, long fractionTicks)
    {
        if (hour > 23)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, start);
        if (minute > 59)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidDateTime, start + MinuteStart);

        // Leap seconds (:60) cannot be represented by TimeOnly/DateTime; reject rather than silently clamp to :59.
        if (second > 59)
        {
            throw ValueError(
                second == 60 ? TomlResourceStrings.Format_Invalid_TomlLeapSecond : TomlResourceStrings.Format_Invalid_TomlInvalidDateTime,
                start + SecondStart);
        }

        long ticks = (((hour * 3600L) + (minute * 60L) + second) * TicksPerSecond) + fractionTicks;
        return new TimeOnly(ticks);
    }

    /// <summary>
    /// Builds a <see cref="DateTime" /> with <see cref="DateTimeKind.Unspecified" /> from the components of the value.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month.</param>
    /// <param name="day">The day.</param>
    /// <param name="hour">The hour.</param>
    /// <param name="minute">The minute.</param>
    /// <param name="second">The second.</param>
    /// <param name="fractionTicks">The fractional-second ticks.</param>
    /// <returns>The date-time.</returns>
    private readonly DateTime MakeDateTime(int year, int month, int day, int hour, int minute, int second, long fractionTicks) =>
        MakeDate(year, month, day).ToDateTime(MakeTime(TimeStart, hour, minute, second, fractionTicks));
}
