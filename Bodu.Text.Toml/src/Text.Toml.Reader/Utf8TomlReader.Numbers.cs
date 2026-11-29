// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReader.Numbers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Toml.Reader;

public ref partial struct Utf8TomlReader
{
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
    /// The commonest number, a plain decimal integer, is tried first. A token it accepts ends at a value terminator
    /// after its digits, so it is neither a date, whose four digits are followed by a hyphen, nor a time, whose two are
    /// followed by a colon, and every token it declines reaches the tests below unchanged.
    /// </remarks>
    private bool TryScanNumberOrDateTime()
    {
        if (TryScanPlainInteger())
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
    /// <see cref="TryScanNumberOrDateTime" /> has already offered the token to <see cref="TryScanPlainInteger" />, so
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
    /// Scans the commonest number, a decimal integer of an optional sign and at most eighteen digits without separators
    /// or a leading zero, in one pass, leaving every other token to the date, time and general number scans.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the token was such an integer and has been read; <see langword="false" />, with the
    /// reader unchanged, when one of the other scans must read it.
    /// </returns>
    /// <remarks>
    /// The integer must end at a value terminator, or at the end of the final block, exactly where the general scan
    /// ends the token. Eighteen digits cannot exceed <see cref="long.MaxValue" />, so the value needs no range check,
    /// and it is the value <see cref="ParseDecimalInteger" /> computes from the same token. Every token the fast path
    /// declines - a date or a time, a separator, a prefix, a fraction or exponent, a leading zero, more digits, a
    /// keyword, or a run that reaches the end of a block that is not final - is read from the token's start by the scan
    /// that reads it without this path, with its errors and positions.
    /// </remarks>
    private bool TryScanPlainInteger()
    {
        const int MaxDigits = 18;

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
        long value = 0;
        while ((uint)pos < (uint)source.Length)
        {
            uint digit = (uint)(source[pos] - (byte)'0');
            if (digit > 9)
                break;

            if (pos - first == MaxDigits)
                return false;

            value = (value * 10) + digit;
            pos++;
        }

        int count = pos - first;
        if (count == 0 || (count > 1 && source[first] == (byte)'0'))
            return false;

        if ((uint)pos < (uint)source.Length ? !IsValueTerminator(source[pos]) : !_isFinalBlock)
            return false;

        _pos = pos;
        SetValueSpan(start, pos - start);
        SetInteger(negative ? -value : value);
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
                    throw NumberError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, i + j);
                continue;
            }

            if (!IsDigit(b))
                throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);

            if (digitCount == 0)
                firstDigit = b;
            digitCount++;
        }

        if (digitCount == 0)
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);
        if (digitCount > 1 && firstDigit == (byte)'0')
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);

        ulong magnitude = 0;
        foreach (byte b in body)
        {
            if (b == (byte)'_')
                continue;

            uint d = (uint)(b - (byte)'0');
            if (magnitude > (ulong.MaxValue - d) / 10)
                throw Error(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange);
            magnitude = (magnitude * 10) + d;
        }

        if (negative)
        {
            if (magnitude > (ulong)long.MaxValue + 1)
                throw Error(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange);
            return magnitude == (ulong)long.MaxValue + 1 ? long.MinValue : -(long)magnitude;
        }

        if (magnitude > long.MaxValue)
            throw Error(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange);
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
                throw NumberError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, PrefixLength + j);
        }

        ulong value = 0;
        foreach (byte b in body)
        {
            if (b == (byte)'_')
                continue;

            int d = HexValue(b);
            if (d < 0 || d >= radix)
                throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);
            if (value > (ulong.MaxValue - (ulong)d) / (ulong)radix)
                throw Error(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange);
            value = (value * (ulong)radix) + (ulong)d;
        }

        if (value > long.MaxValue)
            throw Error(TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange);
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
                    throw NumberError(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, j);
                continue;
            }

            buffer[n++] = (char)b;
        }

        ReadOnlySpan<char> clean = buffer[..n];
        if (!IsValidFloatLiteral(clean))
            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidNumber);

        return double.Parse(clean, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Validates that <paramref name="s" /> is a TOML float literal (underscores already removed).
    /// </summary>
    /// <param name="s">The candidate literal.</param>
    /// <returns><see langword="true" /> when the literal is a valid TOML float.</returns>
    private static bool IsValidFloatLiteral(ReadOnlySpan<char> s)
    {
        int i = 0;
        if (i < s.Length && (s[i] == '+' || s[i] == '-'))
            i++;

        // Integer part: 0 or [1-9][0-9]*.
        int intStart = i;
        while (i < s.Length && s[i] is >= '0' and <= '9')
            i++;
        int intLen = i - intStart;
        if (intLen == 0)
            return false;
        if (intLen > 1 && s[intStart] == '0')
            return false;

        bool hasFraction = false;
        if (i < s.Length && s[i] == '.')
        {
            hasFraction = true;
            i++;
            int fracStart = i;
            while (i < s.Length && s[i] is >= '0' and <= '9')
                i++;
            if (i == fracStart)
                return false;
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
                return false;
        }

        return i == s.Length && (hasFraction || hasExponent);
    }

    /// <summary>
    /// Creates a <see cref="TomlFormatException" /> positioned at a byte of the number token being scanned, for an
    /// error that a specific character of the literal causes, such as a misplaced digit separator.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="index">The index of the offending byte within the token.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    /// A number never spans lines, so the offending byte lies on the token's line, <paramref name="index" /> columns
    /// after the token's first byte.
    /// </remarks>
    private readonly TomlFormatException NumberError(string message, int index) =>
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
