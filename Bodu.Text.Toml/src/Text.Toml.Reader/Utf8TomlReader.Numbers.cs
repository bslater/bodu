// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReader.Numbers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Toml.Reader;

public ref partial struct Utf8TomlReader
{
    /// <summary>The largest number of digits the plain-number scan reads into its significand, which an unsigned 64-bit integer holds whatever they are.</summary>
    private const int MaxPlainDigits = 19;

    /// <summary>The largest number of digits of an integer the plain-number scan reads, which cannot exceed <see cref="long.MaxValue" />.</summary>
    private const int MaxPlainIntegerDigits = 18;

    /// <summary>The largest number of exponent digits the plain-number scan reads, which no exponent it accepts needs more of.</summary>
    private const int MaxPlainExponentDigits = 3;

    /// <summary>The largest power of ten that binary64 holds exactly, 10^22, by its exponent.</summary>
    private const int MaxExactPowerOfTen = 22;

    /// <summary>The largest significand of the plain-number scan that binary64 holds exactly: 2^53, above which not every integer is representable.</summary>
    private const ulong MaxExactSignificand = 1UL << 53;

    /// <summary>
    /// Gets the powers of ten from 10^0 to 10^22, every one of which binary64 holds exactly.
    /// </summary>
    /// <value>The powers, indexed by exponent.</value>
    private static ReadOnlySpan<double> ExactPowersOfTen =>
    [
        1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11,
        1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
    ];

    /// <summary>
    /// Scans a boolean literal, caching its value.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the literal was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    private bool TryScanBoolean()
    {
        if (TryMatchKeyword("true"u8, out bool incomplete))
        {
            _boolValue = true;
        }
        else if (!incomplete && TryMatchKeyword("false"u8, out incomplete))
        {
            _boolValue = false;
        }
        else
        {
            if (incomplete)
                return NeedMoreData();
            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedValue);
        }

        _tokenType = TomlTokenType.Boolean;
        SetValueSpan(_tokenStart, _pos - _tokenStart);
        return true;
    }

    /// <summary>
    /// Consumes <paramref name="keyword" /> when it appears at the cursor followed by a value terminator.
    /// </summary>
    /// <param name="keyword">The keyword bytes to match.</param>
    /// <param name="incomplete">
    /// Set to <see langword="true" /> when the buffer ends inside a possible match on a non-final block, so the
    /// decision needs more data.
    /// </param>
    /// <returns><see langword="true" /> when the keyword was consumed.</returns>
    private bool TryMatchKeyword(ReadOnlySpan<byte> keyword, out bool incomplete)
    {
        incomplete = false;

        int available = Math.Min(keyword.Length, _source.Length - _pos);
        if (!_source.Slice(_pos, available).SequenceEqual(keyword[..available]))
            return false;

        if (available < keyword.Length)
        {
            incomplete = !_isFinalBlock;
            return false;
        }

        int after = _pos + keyword.Length;
        if (after >= _source.Length)
        {
            // The terminator is unseen; on a non-final block the bare token may still grow.
            if (!_isFinalBlock)
            {
                incomplete = true;
                return false;
            }
        }
        else if (!IsValueTerminator(_source[after]))
        {
            return false;
        }

        _pos = after;
        return true;
    }

    /// <summary>
    /// Scans a numeric value, or a date-time value when the cursor matches an RFC 3339 prefix.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the value was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    /// <remarks>
    /// The commonest numbers, a plain decimal integer and a plain decimal float, are tried first. A token that path
    /// accepts ends at a value terminator after its digits, so it is neither a date, whose four digits are followed by
    /// a hyphen, nor a time, whose two are followed by a colon, and every token it declines reaches the tests below
    /// unchanged.
    /// </remarks>
    private bool TryScanNumberOrDateTime()
    {
        if (TryScanPlainNumber())
            return true;

        if (IsDigit(Peek(0)) && IsDigit(Peek(1)) && IsDigit(Peek(2)) && IsDigit(Peek(3)) && Peek(4) == (byte)'-')
            return TryScanDateTime();

        if (IsDigit(Peek(0)) && IsDigit(Peek(1)) && Peek(2) == (byte)':')
            return TryScanLocalTime();

        return TryScanNumber();
    }

    /// <summary>
    /// Scans an integer or float token, validating its grammar and caching the decoded value.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the number was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    /// <remarks>
    /// <see cref="TryScanNumberOrDateTime" /> has already offered the token to <see cref="TryScanPlainNumber" />, so
    /// this scan reads the numbers that path declines.
    /// </remarks>
    private bool TryScanNumber()
    {
        int start = _pos;
        while (!Eof && !IsValueTerminator(Current))
            Advance();

        // A bare token reaching the end of a non-final buffer may still grow.
        if (Eof && !_isFinalBlock)
            return NeedMoreData();

        ReadOnlySpan<byte> token = _source[start.._pos];
        if (token.Length == 0)
            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedValue);

        SetValueSpan(start, token.Length);

        if (token.SequenceEqual("inf"u8) || token.SequenceEqual("+inf"u8))
        {
            SetFloat(double.PositiveInfinity);
            return true;
        }

        if (token.SequenceEqual("-inf"u8))
        {
            SetFloat(double.NegativeInfinity);
            return true;
        }

        if (token.SequenceEqual("nan"u8) || token.SequenceEqual("+nan"u8) || token.SequenceEqual("-nan"u8))
        {
            SetFloat(double.NaN);
            return true;
        }

        if (token.Length >= 2 && token[0] == (byte)'0')
        {
            switch (token[1])
            {
                case (byte)'x':
                    SetInteger(ParseRadixInteger(token, 16));
                    return true;

                case (byte)'o':
                    SetInteger(ParseRadixInteger(token, 8));
                    return true;

                case (byte)'b':
                    SetInteger(ParseRadixInteger(token, 2));
                    return true;
            }
        }

        bool isFloat = token.IndexOf((byte)'.') >= 0 || token.IndexOf((byte)'e') >= 0 || token.IndexOf((byte)'E') >= 0;
        if (isFloat)
            SetFloat(ParseFloat(token));
        else
            SetInteger(ParseDecimalInteger(token));
        return true;
    }

    /// <summary>
    /// Scans the commonest numbers in one pass: a decimal integer of an optional sign and at most eighteen digits, and
    /// a decimal float whose digits make an exactly representable significand and whose power of ten is exact, both
    /// without separators or a leading zero, leaving every other token to the date, time and general number scans.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the token was such a number and has been read; <see langword="false" />, with the
    /// reader unchanged, when one of the other scans must read it.
    /// </returns>
    /// <remarks>
    /// The number must end at a value terminator, or at the end of the final block, exactly where the general scan ends
    /// the token. Eighteen digits cannot exceed <see cref="long.MaxValue" />, so an integer needs no range check, and
    /// it is the value <see cref="ParseDecimalInteger" /> computes from the same token; a float is read by
    /// <see cref="TryScanPlainFloat" />. Every token the fast path declines - a date or a time, a separator, a prefix,
    /// a malformed fraction or exponent, a leading zero, more digits, a keyword, or a run that reaches the end of a
    /// block that is not final - is read from the token's start by the scan that reads it without this path, with its
    /// errors and positions.
    /// </remarks>
    private bool TryScanPlainNumber()
    {
        ReadOnlySpan<byte> source = _source;
        int start = _pos;
        int pos = start;
        bool negative = false;
        if ((uint)pos < (uint)source.Length && (source[pos] == (byte)'-' || source[pos] == (byte)'+'))
        {
            negative = source[pos] == (byte)'-';
            pos++;
        }

        int first = pos;
        ulong value = 0;
        while ((uint)pos < (uint)source.Length)
        {
            uint digit = (uint)(source[pos] - (byte)'0');
            if (digit > 9)
                break;

            if (pos - first == MaxPlainDigits)
                return false;

            value = (value * 10) + digit;
            pos++;
        }

        int count = pos - first;
        if (count == 0 || (count > 1 && source[first] == (byte)'0'))
            return false;

        if ((uint)pos < (uint)source.Length)
        {
            byte next = source[pos];
            if (next == (byte)'.' || next == (byte)'e' || next == (byte)'E')
                return TryScanPlainFloat(source, start, pos, value, count, negative);

            if (!IsValueTerminator(next))
                return false;
        }
        else if (!_isFinalBlock)
        {
            return false;
        }

        if (count > MaxPlainIntegerDigits)
            return false;

        _pos = pos;
        SetValueSpan(start, pos - start);
        long integer = (long)value;
        SetInteger(negative ? -integer : integer);
        return true;
    }

    /// <summary>
    /// Scans the fraction and exponent of a plain decimal float whose sign and integer part
    /// <see cref="TryScanPlainNumber" /> has read, and reads its value when its significand and its power of ten are
    /// both exact in binary64.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="start">The offset at which the token begins, its sign included.</param>
    /// <param name="pos">The offset of the point or the exponent mark that follows the integer part.</param>
    /// <param name="significand">The value of the integer part's digits.</param>
    /// <param name="digits">The number of digits of the integer part.</param>
    /// <param name="negative"><see langword="true" /> when the token begins with a minus sign.</param>
    /// <returns>
    /// <see langword="true" /> when the token was such a float and has been read; <see langword="false" />, with the
    /// reader unchanged, when the general scan must read it.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The token is <c>int [ "." digits ] [ ("e" / "E") [ sign ] digits ]</c>, with a fraction or an exponent, which is
    /// the TOML float grammar without digit separators, and it ends where the general scan ends it. Its value is its
    /// significand, every digit of the integer part and the fraction, times ten to the power of the exponent less the
    /// number of fraction digits.
    /// </para>
    /// <para>
    /// A significand of at most 2^53 and a power of ten from 10^-22 to 10^22 are both exact binary64 values, so one
    /// multiplication or division by the power, which IEEE 754 rounds correctly, gives the correctly rounded value of
    /// the literal. That is the value <see cref="double.Parse(ReadOnlySpan{char}, NumberStyles, IFormatProvider)" />,
    /// which rounds correctly too, gives <see cref="ParseFloat" />, and rounding to nearest is symmetric, so the sign
    /// is applied after it. Any other token - more digits, a larger power, a separator, or a fraction or exponent
    /// without digits - is declined.
    /// </para>
    /// </remarks>
    private bool TryScanPlainFloat(ReadOnlySpan<byte> source, int start, int pos, ulong significand, int digits, bool negative)
    {
        int scale = 0;
        if (source[pos] == (byte)'.')
        {
            int fraction = ++pos;
            while ((uint)pos < (uint)source.Length)
            {
                uint digit = (uint)(source[pos] - (byte)'0');
                if (digit > 9)
                    break;

                if (digits == MaxPlainDigits)
                    return false;

                significand = (significand * 10) + digit;
                digits++;
                pos++;
            }

            if (pos == fraction)
                return false;

            scale = fraction - pos;
        }

        if ((uint)pos < (uint)source.Length && (source[pos] == (byte)'e' || source[pos] == (byte)'E'))
        {
            pos++;
            bool negativeExponent = false;
            if ((uint)pos < (uint)source.Length && (source[pos] == (byte)'-' || source[pos] == (byte)'+'))
            {
                negativeExponent = source[pos] == (byte)'-';
                pos++;
            }

            int first = pos;
            int exponent = 0;
            while ((uint)pos < (uint)source.Length)
            {
                uint digit = (uint)(source[pos] - (byte)'0');
                if (digit > 9)
                    break;

                if (pos - first == MaxPlainExponentDigits)
                    return false;

                exponent = (exponent * 10) + (int)digit;
                pos++;
            }

            if (pos == first)
                return false;

            scale += negativeExponent ? -exponent : exponent;
        }

        if ((uint)pos < (uint)source.Length ? !IsValueTerminator(source[pos]) : !_isFinalBlock)
            return false;

        if (significand > MaxExactSignificand || scale < -MaxExactPowerOfTen || scale > MaxExactPowerOfTen)
            return false;

        double magnitude = scale < 0 ? significand / ExactPowersOfTen[-scale] : significand * ExactPowersOfTen[scale];
        _pos = pos;
        SetValueSpan(start, pos - start);
        SetFloat(negative ? -magnitude : magnitude);
        return true;
    }

    /// <summary>
    /// Records the current token as an <see cref="TomlTokenType.Integer" /> carrying <paramref name="value" />.
    /// </summary>
    /// <param name="value">The decoded integer value.</param>
    private void SetInteger(long value)
    {
        _longValue = value;
        _tokenType = TomlTokenType.Integer;
    }

    /// <summary>
    /// Records the current token as a <see cref="TomlTokenType.Float" /> carrying <paramref name="value" />.
    /// </summary>
    /// <param name="value">The decoded floating-point value.</param>
    private void SetFloat(double value)
    {
        _doubleValue = value;
        _tokenType = TomlTokenType.Float;
    }

    /// <summary>
    /// Parses a decimal integer token, enforcing underscore placement, the leading-zero rule, and the
    /// <see cref="long" /> range.
    /// </summary>
    /// <param name="token">The token bytes, including any sign.</param>
    /// <returns>The integer value.</returns>
    private readonly long ParseDecimalInteger(ReadOnlySpan<byte> token)
    {
        int i = 0;
        bool negative = false;
        if (token[0] == (byte)'+' || token[0] == (byte)'-')
        {
            negative = token[0] == (byte)'-';
            i = 1;
        }

        ReadOnlySpan<byte> body = token[i..];
        if (body.IsEmpty)
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);

        int digitCount = 0;
        byte firstDigit = 0;
        for (int j = 0; j < body.Length; j++)
        {
            byte b = body[j];
            if (b == (byte)'_')
            {
                if (j == 0 || j == body.Length - 1 || !IsDigit(body[j - 1]) || !IsDigit(body[j + 1]))
                    throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, i + j);
                continue;
            }

            if (!IsDigit(b))
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, i + j);

            if (digitCount == 0)
                firstDigit = b;
            digitCount++;
        }

        if (digitCount == 0)
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);
        if (digitCount > 1 && firstDigit == (byte)'0')
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, i);

        ulong magnitude = 0;
        foreach (byte b in body)
        {
            if (b == (byte)'_')
                continue;

            uint d = (uint)(b - (byte)'0');
            if (magnitude > (ulong.MaxValue - d) / 10)
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange, 0);
            magnitude = (magnitude * 10) + d;
        }

        if (negative)
        {
            if (magnitude > (ulong)long.MaxValue + 1)
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange, 0);
            return magnitude == (ulong)long.MaxValue + 1 ? long.MinValue : -(long)magnitude;
        }

        if (magnitude > long.MaxValue)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange, 0);
        return (long)magnitude;
    }

    /// <summary>
    /// Parses a hexadecimal, octal, or binary integer token, enforcing underscore placement and the <see cref="long" />
    /// range.
    /// </summary>
    /// <param name="token">The token bytes, starting with the two-byte radix prefix.</param>
    /// <param name="radix">The numeric base (16, 8, or 2).</param>
    /// <returns>The integer value.</returns>
    private readonly long ParseRadixInteger(ReadOnlySpan<byte> token, int radix)
    {
        const int PrefixLength = 2;
        ReadOnlySpan<byte> body = token[PrefixLength..];
        if (body.IsEmpty)
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);

        bool allowHexLetters = radix == 16;
        for (int j = 0; j < body.Length; j++)
        {
            if (body[j] != (byte)'_')
                continue;

            if (j == 0 || j == body.Length - 1 || !IsNeighborDigit(body[j - 1], allowHexLetters) || !IsNeighborDigit(body[j + 1], allowHexLetters))
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, PrefixLength + j);
        }

        ulong value = 0;
        for (int j = 0; j < body.Length; j++)
        {
            byte b = body[j];
            if (b == (byte)'_')
                continue;

            int d = HexValue(b);
            if (d < 0 || d >= radix)
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, PrefixLength + j);
            if (value > (ulong.MaxValue - (ulong)d) / (ulong)radix)
                throw ValueError(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange, 0);
            value = (value * (ulong)radix) + (ulong)d;
        }

        if (value > long.MaxValue)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange, 0);
        return (long)value;
    }

    /// <summary>
    /// Parses a floating-point token, enforcing underscore placement and the TOML float grammar.
    /// </summary>
    /// <param name="token">The token bytes.</param>
    /// <returns>The float value.</returns>
    private readonly double ParseFloat(ReadOnlySpan<byte> token)
    {
        Span<char> buffer = token.Length <= 128 ? stackalloc char[128] : new char[token.Length];
        int n = 0;
        for (int j = 0; j < token.Length; j++)
        {
            byte b = token[j];
            if (b == (byte)'_')
            {
                if (j == 0 || j == token.Length - 1 || !IsDigit(token[j - 1]) || !IsDigit(token[j + 1]))
                    throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, j);
                continue;
            }

            buffer[n++] = (char)b;
        }

        ReadOnlySpan<char> clean = buffer[..n];
        int invalid = IndexOfInvalidFloatCharacter(clean);
        if (invalid >= 0)
            throw ValueError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, IndexWithSeparators(token, invalid));

        return double.Parse(clean, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Finds the byte of a number token that is a given character of the token without its digit separators.
    /// </summary>
    /// <param name="token">The token bytes.</param>
    /// <param name="index">
    /// The index of the character once the separators are removed, or their count for the end.
    /// </param>
    /// <returns>The index of the byte, or the token's length for the end.</returns>
    private static int IndexWithSeparators(ReadOnlySpan<byte> token, int index)
    {
        int at = 0;
        while (at < token.Length && (index > 0 || token[at] == (byte)'_'))
        {
            if (token[at] != (byte)'_')
                index--;
            at++;
        }

        return at;
    }

    /// <summary>
    /// Finds the first character that keeps <paramref name="s" /> from being a TOML float literal (underscores already
    /// removed).
    /// </summary>
    /// <param name="s">The candidate literal.</param>
    /// <returns>
    /// The index of the character, which is the literal's length where a digit is missing from its end, or -1 when the
    /// literal is a valid TOML float.
    /// </returns>
    private static int IndexOfInvalidFloatCharacter(ReadOnlySpan<char> s)
    {
        int i = 0;
        if (i < s.Length && (s[i] == '+' || s[i] == '-'))
            i++;

        // Integer part: 0 or [1-9][0-9]*.
        int intStart = i;
        while (i < s.Length && s[i] is >= '0' and <= '9')
            i++;
        int intLen = i - intStart;
        if (intLen == 0 || (intLen > 1 && s[intStart] == '0'))
            return intStart;

        bool hasFraction = false;
        if (i < s.Length && s[i] == '.')
        {
            hasFraction = true;
            i++;
            int fracStart = i;
            while (i < s.Length && s[i] is >= '0' and <= '9')
                i++;
            if (i == fracStart)
                return i;
        }

        bool hasExponent = false;
        if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
        {
            hasExponent = true;
            i++;
            if (i < s.Length && (s[i] == '+' || s[i] == '-'))
                i++;
            int expStart = i;
            while (i < s.Length && s[i] is >= '0' and <= '9')
                i++;
            if (i == expStart)
                return i;
        }

        return i == s.Length && (hasFraction || hasExponent) ? -1 : i;
    }

    /// <summary>
    /// Creates a <see cref="TomlFormatException" /> positioned at a byte of the number, date or time being scanned, for
    /// an error that a specific part of the literal causes, such as a misplaced digit separator.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="index">The index of the offending byte within the token, zero for the value as a whole.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    /// None of these values spans lines, so the offending byte lies on the token's line, <paramref name="index" />
    /// columns after the token's first byte.
    /// </remarks>
    private readonly TomlFormatException ValueError(string message, int index) =>
        new(message, _tokenLine, _tokenColumn + index, _tokenStart + index);

    /// <summary>
    /// Indicates whether <paramref name="b" /> may sit adjacent to an underscore in a numeric literal of the given
    /// class.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <param name="allowHexLetters">When <see langword="true" />, hexadecimal letters are permitted.</param>
    /// <returns><see langword="true" /> when the byte is a permitted neighbor digit.</returns>
    private static bool IsNeighborDigit(byte b, bool allowHexLetters) =>
        allowHexLetters ? HexValue(b) >= 0 : IsDigit(b);
}
