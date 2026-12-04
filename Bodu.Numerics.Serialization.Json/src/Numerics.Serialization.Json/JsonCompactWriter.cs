// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonCompactWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

/// <summary>
/// Writes the compact string forms of the numeric types, formatting their text on the stack, or in a pooled array when
/// it is long, rather than through the strings their <c>ToString</c> methods return.
/// </summary>
/// <remarks>
/// <para>
/// Each form is the text the type's <c>ToString(null, CultureInfo.InvariantCulture)</c> returns. The types' own
/// <c>TryFormat</c> methods format that string and copy it, so this class composes the same text from the same parts:
/// the components, each formatted by its own <see cref="ISpanFormattable.TryFormat" /> under the invariant culture, and
/// the brackets, separators and symbols the types write around them.
/// </para>
/// <para>
/// Only forms over the built-in number types (<see cref="IsBuiltInNumber{T}" />) are composed here. A form over any
/// other component type is still written from the string its <c>ToString</c> returns, as is text longer than
/// <see cref="MaxPooledLength" />, and text that does not fit the buffer its bound sized.
/// </para>
/// <para>
/// The text reaches the writer as characters, through
/// <see cref="Utf8JsonWriter.WriteStringValue(ReadOnlySpan{char})" />, the overload
/// <see cref="Utf8JsonWriter.WriteStringValue(string)" /> passes a string's characters to, so the writer validates and
/// escapes it exactly as it did the string.
/// </para>
/// </remarks>
internal static class JsonCompactWriter
{
    /// <summary>The number of characters of text formatted on the stack; longer text is formatted in a pooled array.</summary>
    internal const int StackBufferLength = 128;

    /// <summary>The length of the longest text formatted in a pooled array; longer text, which only an extreme value has, is formatted as a string, so the pool never keeps a larger array.</summary>
    internal const int MaxPooledLength = 1024 * 1024;

    /// <summary>The length of the longest invariant text of a built-in number type other than <see cref="BigInteger" />, the 40 characters of <see cref="Int128.MinValue" />.</summary>
    private const int MaxFixedLength = 40;

    /// <summary>The compact form of every empty interval, the empty-set glyph <see cref="Interval{T}.ToString()" /> writes.</summary>
    private const string EmptyIntervalText = "∅";

    /// <summary>
    /// Writes the compact form of <paramref name="value" />, the text
    /// <see cref="Fraction{T}.ToString(string?, IFormatProvider?)" /> returns for the invariant culture:
    /// <c>numerator/denominator</c>, or the numerator alone when the denominator is one.
    /// </summary>
    /// <typeparam name="T">The backing integer type of the fraction.</typeparam>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The fraction to write.</param>
    /// <remarks>
    /// <see cref="Fraction{T}" /> formats its components as the <see cref="BigInteger" /> values they convert to, whose
    /// text <see cref="TryFormatInteger{T}" /> writes without the conversion.
    /// </remarks>
    internal static void WriteFraction<T>(Utf8JsonWriter writer, Fraction<T> value)
        where T : IBinaryInteger<T>
    {
        if (!IsBuiltInNumber<T>())
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        T numerator = value.Numerator;
        T denominator = value.Denominator;
        long maxLength = denominator == T.One
            ? MaxComponentLength(numerator)
            : MaxComponentLength(numerator) + 1 + MaxComponentLength(denominator);
        if (maxLength > MaxPooledLength)
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        char[]? rented = null;
        Span<char> buffer = maxLength <= StackBufferLength
            ? stackalloc char[StackBufferLength]
            : (rented = ArrayPool<char>.Shared.Rent((int)maxLength));

        if (TryFormatFraction(numerator, denominator, buffer, out int written))
            writer.WriteStringValue(buffer[..written]);
        else
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));

        if (rented is not null)
            ArrayPool<char>.Shared.Return(rented);
    }

    /// <summary>
    /// Writes the compact form of <paramref name="value" />, the ISO 31-11 bracket notation
    /// <see cref="Interval{T}.ToString(string?, IFormatProvider?)" /> returns for the invariant culture, such as
    /// <c>[1, 5)</c>, or the empty-set glyph <c>∅</c>.
    /// </summary>
    /// <typeparam name="T">The numeric endpoint type of the interval.</typeparam>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The interval to write.</param>
    internal static void WriteInterval<T>(Utf8JsonWriter writer, Interval<T> value)
        where T : INumber<T>
    {
        if (!IsBuiltInNumber<T>())
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        if (value.IsEmpty)
        {
            writer.WriteStringValue(EmptyIntervalText);
            return;
        }

        // The two brackets and the ", " between the endpoints, then each endpoint or the two-character symbol of an
        // unbounded side.
        long maxLength = 4
            + (value.LowerUnbounded ? 2 : MaxComponentLength(value.Lower))
            + (value.UpperUnbounded ? 2 : MaxComponentLength(value.Upper));
        if (maxLength > MaxPooledLength)
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        char[]? rented = null;
        Span<char> buffer = maxLength <= StackBufferLength
            ? stackalloc char[StackBufferLength]
            : (rented = ArrayPool<char>.Shared.Rent((int)maxLength));

        if (TryFormatInterval(value, buffer, out int written))
            writer.WriteStringValue(buffer[..written]);
        else
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));

        if (rented is not null)
            ArrayPool<char>.Shared.Return(rented);
    }

    /// <summary>
    /// Writes the compact form of <paramref name="value" />, the text
    /// <see cref="Complex{T}.ToString(string?, IFormatProvider?)" /> returns for the invariant culture:
    /// <c>&lt;real; imaginary&gt;</c>.
    /// </summary>
    /// <typeparam name="T">The floating-point component type of the complex value.</typeparam>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The complex value to write.</param>
    /// <remarks>
    /// The text of a built-in floating-point component is at most 24 characters long, so the form always fits the stack
    /// buffer.
    /// </remarks>
    internal static void WriteComplex<T>(Utf8JsonWriter writer, Complex<T> value)
        where T : IFloatingPointIeee754<T>
    {
        if (!IsBuiltInNumber<T>())
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        Span<char> buffer = stackalloc char[StackBufferLength];
        if (TryFormatComplex(value, buffer, out int written))
            writer.WriteStringValue(buffer[..written]);
        else
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Writes the compact form of <paramref name="value" />, the plain decimal text
    /// <see cref="BigDecimal.ToString(string?, IFormatProvider?)" /> returns for the invariant culture, such as
    /// <c>-12.34</c>.
    /// </summary>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The decimal to write.</param>
    internal static void WriteBigDecimal(Utf8JsonWriter writer, BigDecimal value)
    {
        long maxLength = MaxLength(value);
        if (maxLength > MaxPooledLength)
        {
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        char[]? rented = null;
        Span<char> buffer = maxLength <= StackBufferLength
            ? stackalloc char[StackBufferLength]
            : (rented = ArrayPool<char>.Shared.Rent((int)maxLength));

        if (TryFormatBigDecimal(value, buffer, out int written))
            writer.WriteStringValue(buffer[..written]);
        else
            writer.WriteStringValue(value.ToString(null, CultureInfo.InvariantCulture));

        if (rented is not null)
            ArrayPool<char>.Shared.Return(rented);
    }

    /// <summary>
    /// Attempts to format the compact form of the fraction <paramref name="numerator" /> over
    /// <paramref name="denominator" /> into <paramref name="destination" />.
    /// </summary>
    /// <typeparam name="T">The backing integer type of the fraction, one of the built-in integer types.</typeparam>
    /// <param name="numerator">The canonical numerator.</param>
    /// <param name="denominator">The canonical denominator.</param>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">When this method returns, the number of characters written.</param>
    /// <returns>
    /// <see langword="true" /> when the text fits <paramref name="destination" />; otherwise <see langword="false" />.
    /// </returns>
    internal static bool TryFormatFraction<T>(T numerator, T denominator, Span<char> destination, out int charsWritten)
        where T : IBinaryInteger<T>
    {
        if (!TryFormatInteger(numerator, destination, out charsWritten))
            return false;

        if (denominator == T.One)
            return true;

        if (charsWritten < destination.Length && TryFormatInteger(denominator, destination[(charsWritten + 1)..], out int denominatorWritten))
        {
            destination[charsWritten] = '/';
            charsWritten += 1 + denominatorWritten;
            return true;
        }

        charsWritten = 0;
        return false;
    }

    /// <summary>
    /// Attempts to format <paramref name="value" /> into <paramref name="destination" /> as the invariant text of the
    /// <see cref="BigInteger" /> it converts to, the text <see cref="Fraction{T}" /> writes for a component.
    /// </summary>
    /// <typeparam name="T">The integer type, one of the built-in integer types.</typeparam>
    /// <param name="value">The integer to format.</param>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">When this method returns, the number of characters written.</param>
    /// <returns>
    /// <see langword="true" /> when the text fits <paramref name="destination" />; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Without a format string, every built-in integer type writes its value as <see cref="BigInteger" /> does: a minus
    /// sign for a negative value, then the decimal digits. <see cref="char" /> alone writes its character, so its code
    /// is written instead.
    /// </remarks>
    internal static bool TryFormatInteger<T>(T value, Span<char> destination, out int charsWritten)
        where T : IBinaryInteger<T>
    {
        if (typeof(T) == typeof(char))
            return ((ushort)(char)(object)value).TryFormat(destination, out charsWritten, default, CultureInfo.InvariantCulture);

        if (typeof(T) == typeof(BigInteger))
            return TryFormatBigInteger((BigInteger)(object)value, destination, out charsWritten);

        return value.TryFormat(destination, out charsWritten, default, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Attempts to format the invariant text of <paramref name="value" /> into <paramref name="destination" />.
    /// </summary>
    /// <param name="value">The integer to format.</param>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">When this method returns, the number of characters written.</param>
    /// <returns>
    /// <see langword="true" /> when the text fits <paramref name="destination" />; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A value in the range of <see cref="long" /> is formatted as a <see cref="long" />, whose text is the same, since
    /// .NET 8 formats a <see cref="BigInteger" /> beyond the range of <see cref="int" /> more slowly and allocates
    /// while doing it.
    /// </remarks>
    internal static bool TryFormatBigInteger(BigInteger value, Span<char> destination, out int charsWritten) =>
        value >= long.MinValue && value <= long.MaxValue
            ? ((long)value).TryFormat(destination, out charsWritten, default, CultureInfo.InvariantCulture)
            : value.TryFormat(destination, out charsWritten, default, CultureInfo.InvariantCulture);

    /// <summary>
    /// Attempts to format the compact form of <paramref name="value" /> into <paramref name="destination" />.
    /// </summary>
    /// <typeparam name="T">The numeric endpoint type of the interval.</typeparam>
    /// <param name="value">The interval to format.</param>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">When this method returns, the number of characters written.</param>
    /// <returns>
    /// <see langword="true" /> when the text fits <paramref name="destination" />; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// <see cref="Interval{T}" /> writes an unbounded side as <c>-&#x221E;</c> or <c>+&#x221E;</c>, and separates the
    /// endpoints with <c>", "</c> under a culture whose decimal separator is not a comma, which the invariant culture's
    /// is not.
    /// </remarks>
    internal static bool TryFormatInterval<T>(Interval<T> value, Span<char> destination, out int charsWritten)
        where T : INumber<T>
    {
        if (value.IsEmpty)
        {
            bool copied = EmptyIntervalText.TryCopyTo(destination);
            charsWritten = copied ? EmptyIntervalText.Length : 0;
            return copied;
        }

        char lower = value.LowerInclusive ? '[' : '(';
        char upper = value.UpperInclusive ? ']' : ')';
        CultureInfo invariant = CultureInfo.InvariantCulture;

        if (value.LowerUnbounded && value.UpperUnbounded)
            return destination.TryWrite(invariant, $"{lower}-∞, +∞{upper}", out charsWritten);

        if (value.LowerUnbounded)
            return destination.TryWrite(invariant, $"{lower}-∞, {value.Upper}{upper}", out charsWritten);

        if (value.UpperUnbounded)
            return destination.TryWrite(invariant, $"{lower}{value.Lower}, +∞{upper}", out charsWritten);

        return destination.TryWrite(invariant, $"{lower}{value.Lower}, {value.Upper}{upper}", out charsWritten);
    }

    /// <summary>
    /// Attempts to format the compact form of <paramref name="value" /> into <paramref name="destination" />.
    /// </summary>
    /// <typeparam name="T">The floating-point component type of the complex value.</typeparam>
    /// <param name="value">The complex value to format.</param>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">When this method returns, the number of characters written.</param>
    /// <returns>
    /// <see langword="true" /> when the text fits <paramref name="destination" />; otherwise <see langword="false" />.
    /// </returns>
    internal static bool TryFormatComplex<T>(Complex<T> value, Span<char> destination, out int charsWritten)
        where T : IFloatingPointIeee754<T> =>
        destination.TryWrite(CultureInfo.InvariantCulture, $"<{value.Real}; {value.Imaginary}>", out charsWritten);

    /// <summary>
    /// Attempts to format the compact form of <paramref name="value" /> into <paramref name="destination" />.
    /// </summary>
    /// <param name="value">The decimal to format.</param>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">When this method returns, the number of characters written.</param>
    /// <returns>
    /// <see langword="true" /> when the text fits <paramref name="destination" />; otherwise <see langword="false" />,
    /// as also for a negative scale, which no <see cref="BigDecimal" /> constructor leaves.
    /// </returns>
    /// <remarks>
    /// <see cref="BigDecimal" /> writes a minus sign for a negative value, then the digits of the unscaled value's
    /// magnitude; for a positive scale it pads the digits with leading zeros to one more than the scale and puts the
    /// decimal point before the last scale digits.
    /// </remarks>
    internal static bool TryFormatBigDecimal(BigDecimal value, Span<char> destination, out int charsWritten)
    {
        charsWritten = 0;
        int scale = value.Scale;
        int sign = value.Sign < 0 ? 1 : 0;
        if (scale < 0
            || destination.Length < sign
            || !TryFormatBigInteger(BigInteger.Abs(value.UnscaledValue), destination[sign..], out int digitCount))
        {
            return false;
        }

        if (sign != 0)
            destination[0] = '-';

        if (scale == 0)
        {
            charsWritten = sign + digitCount;
            return true;
        }

        int integerDigits = Math.Max(digitCount - scale, 1);
        long length = (long)sign + integerDigits + 1 + scale;
        if (length > destination.Length)
            return false;

        Span<char> body = destination[sign..(int)length];
        if (digitCount > scale)
        {
            // Move the fractional digits one place to the right to make room for the point.
            body.Slice(integerDigits, scale).CopyTo(body[(integerDigits + 1)..]);
            body[integerDigits] = '.';
        }
        else
        {
            // Move the digits to the end, and lead them with "0." and the zeros the padding adds.
            body[..digitCount].CopyTo(body[^digitCount..]);
            body[0] = '0';
            body[1] = '.';
            body[2..^digitCount].Fill('0');
        }

        charsWritten = (int)length;
        return true;
    }

    /// <summary>
    /// Returns an upper bound on the number of characters of the invariant text of <paramref name="value" />.
    /// </summary>
    /// <param name="value">The integer whose text is measured.</param>
    /// <returns>The bound: a minus sign for a negative value, and <see cref="MaxDigitCount" /> digits.</returns>
    internal static long MaxLength(BigInteger value) =>
        MaxDigitCount(value) + (value.Sign < 0 ? 1 : 0);

    /// <summary>
    /// Returns an upper bound on the number of characters of the compact form of <paramref name="value" />.
    /// </summary>
    /// <param name="value">The decimal whose text is measured.</param>
    /// <returns>
    /// The bound: a minus sign for a negative value, the digits of the unscaled value, padded to one more than the
    /// scale when the scale is positive, and the decimal point; <see cref="long.MaxValue" /> for a negative scale.
    /// </returns>
    internal static long MaxLength(BigDecimal value)
    {
        int scale = value.Scale;
        if (scale < 0)
            return long.MaxValue;

        long sign = value.Sign < 0 ? 1 : 0;
        long digits = MaxDigitCount(value.UnscaledValue);
        return scale == 0 ? sign + digits : sign + Math.Max(digits, scale + 1L) + 1;
    }

    /// <summary>
    /// Returns an upper bound on the number of decimal digits of the magnitude of <paramref name="value" />.
    /// </summary>
    /// <param name="value">The integer whose digits are counted.</param>
    /// <returns>The bound, at least one.</returns>
    /// <remarks>
    /// The magnitude has at most one bit more than <see cref="BigInteger.GetBitLength" /> reports, which leaves out the
    /// sign bit: a negative power of two has one bit fewer than its magnitude. An integer below <c>2^b</c> has at most
    /// <c>floor(b log10 2) + 1</c> digits, and <c>30103 / 100000</c> is slightly more than <c>log10 2</c>.
    /// </remarks>
    internal static long MaxDigitCount(BigInteger value) =>
        ((value.GetBitLength() + 1) * 30103 / 100000) + 1;

    /// <summary>
    /// Returns whether <typeparamref name="T" /> is a built-in number type, whose text this class formats in place.
    /// </summary>
    /// <typeparam name="T">The component type.</typeparam>
    /// <returns>
    /// <see langword="true" /> for the integer types of the BCL, <see cref="char" />, <see cref="BigInteger" />,
    /// <see cref="Half" />, <see cref="float" />, <see cref="double" />, <see cref="decimal" />, and
    /// <see cref="NFloat" />; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Formatted without a format string, the <see cref="ISpanFormattable.TryFormat" /> of each of these types writes
    /// exactly the text its <see cref="IFormattable.ToString(string?, IFormatProvider?)" /> returns, and each integer
    /// type converts to <see cref="BigInteger" /> without fail and writes the text that value has (<see cref="TryFormatInteger{T}" />).
    /// A type outside the list may format its two ways differently, so its forms are still written from the string.
    /// </para>
    /// <para>
    /// Each type test is a constant in the code compiled for a value type, so the JIT removes the tests.
    /// </para>
    /// </remarks>
    internal static bool IsBuiltInNumber<T>() =>
        typeof(T) == typeof(int) || typeof(T) == typeof(long) || typeof(T) == typeof(short) || typeof(T) == typeof(sbyte)
        || typeof(T) == typeof(uint) || typeof(T) == typeof(ulong) || typeof(T) == typeof(ushort) || typeof(T) == typeof(byte)
        || typeof(T) == typeof(nint) || typeof(T) == typeof(nuint) || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
        || typeof(T) == typeof(char) || typeof(T) == typeof(BigInteger) || typeof(T) == typeof(Half) || typeof(T) == typeof(float)
        || typeof(T) == typeof(double) || typeof(T) == typeof(decimal) || typeof(T) == typeof(NFloat);

    /// <summary>
    /// Returns an upper bound on the number of characters of the invariant text of <paramref name="value" />, a
    /// component of a built-in number type.
    /// </summary>
    /// <typeparam name="T">The component type, one of the built-in number types.</typeparam>
    /// <param name="value">The component.</param>
    /// <returns>
    /// The bound: <see cref="MaxLength(BigInteger)" /> for a <see cref="BigInteger" />, and 40 otherwise.
    /// </returns>
    private static long MaxComponentLength<T>(T value)
        where T : INumberBase<T> =>
        typeof(T) == typeof(BigInteger) ? MaxLength((BigInteger)(object)value) : MaxFixedLength;
}
