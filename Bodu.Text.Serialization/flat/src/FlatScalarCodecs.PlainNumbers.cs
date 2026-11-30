// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.PlainNumbers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

internal static partial class FlatScalarCodecs
{
    /// <summary>The most digits a plain number is read with: every 18-digit number fits a <see cref="long" />, and every 19-digit one a <see cref="ulong" />.</summary>
    private const int MaxPlainIntegerDigits = 18;

    /// <summary>The most digits a plain <see cref="double" /> is read with, so that they fit a <see cref="ulong" />.</summary>
    private const int MaxPlainDoubleDigits = 19;

    /// <summary>The largest digits a plain <see cref="double" /> is read with, written without the point: 2^53, beyond which a <see cref="double" /> no longer holds every integer.</summary>
    private const ulong MaxExactDoubleDigits = 1UL << 53;

    /// <summary>The powers of ten from 10^0 to 10^22, each of which a <see cref="double" /> holds exactly.</summary>
    private static readonly double[] s_exactPowersOfTen =
    [
        1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20,
        1e21, 1e22,
    ];

    /// <summary>
    /// Attempts to read the plainest text of an integer: an optional <c>-</c>, then one to eighteen ASCII digits.
    /// </summary>
    /// <param name="utf8">The UTF-8 text.</param>
    /// <param name="value">When this method returns <see langword="true" />, the integer; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when the text is exactly that form; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Text of this form parses with <see cref="System.Globalization.NumberStyles.Integer" /> and the invariant culture
    /// to exactly this value, whose magnitude is below 10^18; any other text, a sign of <c>+</c>, white space, a
    /// thousands separator or more digits included, is left to the type's own parser.
    /// </remarks>
    private static bool TryReadPlainInteger(ReadOnlySpan<byte> utf8, out long value)
    {
        value = 0;
        int index = utf8.Length > 0 && utf8[0] == (byte)'-' ? 1 : 0;
        int digits = utf8.Length - index;
        if ((uint)(digits - 1) >= MaxPlainIntegerDigits)
            return false;

        long magnitude = 0;
        for (; index < utf8.Length; index++)
        {
            uint digit = (uint)(utf8[index] - '0');
            if (digit > 9)
                return false;

            magnitude = (magnitude * 10) + digit;
        }

        value = utf8[0] == (byte)'-' ? -magnitude : magnitude;
        return true;
    }

    /// <summary>
    /// Attempts to read the plainest text of a <see cref="double" /> whose value is exactly the quotient of two numbers
    /// a <see cref="double" /> holds: an optional <c>-</c>, one or more ASCII digits, and an optional point followed by
    /// one or more ASCII digits, at most nineteen digits in all, which together, without the point, are at most 2^53,
    /// and at most 22 of which follow the point.
    /// </summary>
    /// <param name="utf8">The UTF-8 text.</param>
    /// <param name="value">When this method returns <see langword="true" />, the value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when the text is exactly that form; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The digits, read as an integer, and the power of ten the point stands for are both held exactly, so the one
    /// division gives their quotient correctly rounded, which is the value the floating-point parser gives the text, as
    /// it rounds correctly; a <c>-</c> before zero gives negative zero, as that parser does. Any other text, an
    /// exponent, white space or a thousands separator included, is left to the type's own parser.
    /// </remarks>
    private static bool TryReadPlainDouble(ReadOnlySpan<byte> utf8, out double value)
    {
        value = 0;
        bool negative = utf8.Length > 0 && utf8[0] == (byte)'-';
        int index = negative ? 1 : 0;
        ulong mantissa = 0;
        int digits = 0;
        int fractionDigits = -1;

        for (; index < utf8.Length; index++)
        {
            byte current = utf8[index];
            uint digit = (uint)(current - '0');
            if (digit <= 9)
            {
                if (++digits > MaxPlainDoubleDigits)
                    return false;

                mantissa = (mantissa * 10) + digit;
                if (fractionDigits >= 0)
                    fractionDigits++;

                continue;
            }

            // One point, with a digit before it.
            if (current != (byte)'.' || fractionDigits >= 0 || digits == 0)
                return false;

            fractionDigits = 0;
        }

        if (digits == 0 || fractionDigits == 0 || mantissa > MaxExactDoubleDigits || fractionDigits >= s_exactPowersOfTen.Length)
            return false;

        double quotient = fractionDigits > 0 ? (double)mantissa / s_exactPowersOfTen[fractionDigits] : mantissa;
        value = negative ? -quotient : quotient;
        return true;
    }
}
