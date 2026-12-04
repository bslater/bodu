// ---------------------------------------------------------------------------------------------------------------
// <copyright file="JsonNumberWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Bodu.Numerics.Serialization.Json;

/// <summary>
/// Writes the numeric components of the object forms as JSON numbers, without boxing them or allocating their text.
/// </summary>
internal static class JsonNumberWriter
{
    /// <summary>The number of bytes of formatted text written on the stack; longer text is formatted as a string.</summary>
    private const int StackBufferLength = 128;

    /// <summary>
    /// Writes <paramref name="value" /> as a raw JSON number in the invariant culture, or, when it is not finite, as a
    /// JSON string holding the same text.
    /// </summary>
    /// <typeparam name="T">The numeric type of the value.</typeparam>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The value to write.</param>
    /// <remarks>
    /// <para>
    /// Writing the text rather than calling one of the writer's typed overloads keeps a value wider or more precise
    /// than those overloads exact. A NaN or infinite value, which JSON has no number for, is written as its name (<c>"NaN"</c>,
    /// <c>"Infinity"</c>, or <c>"-Infinity"</c>), as <c>System.Text.Json</c> writes its named floating-point literals.
    /// </para>
    /// <para>
    /// The writer reads raw text back to check that it is one JSON value, which costs more than formatting it. The
    /// check is skipped only for the types <see cref="IsJsonNumberText{T}" /> names, whose text is always a JSON
    /// number; the bytes written are the same either way.
    /// </para>
    /// <para>
    /// A <see cref="BigInteger" /> in the range of <see cref="long" /> is written as that <see cref="long" />, whose
    /// text is the same and is formatted faster, and on .NET 8 without the allocation formatting a
    /// <see cref="BigInteger" /> beyond the range of <see cref="int" /> makes. A longer one whose text may not fit the
    /// stack buffer is written by <see cref="WriteLongBigInteger" /> instead, so that it is formatted once rather than
    /// first into a buffer it does not fit and then again as a string.
    /// </para>
    /// </remarks>
    internal static void WriteNumberValue<T>(Utf8JsonWriter writer, T value)
        where T : INumberBase<T>
    {
        if (typeof(T) == typeof(BigInteger))
        {
            var integer = (BigInteger)(object)value;
            if (integer >= long.MinValue && integer <= long.MaxValue)
            {
                WriteNumberValue(writer, (long)integer);
                return;
            }

            if (JsonCompactWriter.MaxLength(integer) > StackBufferLength)
            {
                WriteLongBigInteger(writer, integer);
                return;
            }
        }

        Span<byte> buffer = stackalloc byte[StackBufferLength];
        if (value.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture))
        {
            if (T.IsFinite(value))
                writer.WriteRawValue(buffer[..written], skipInputValidation: IsJsonNumberText<T>());
            else
                writer.WriteStringValue(buffer[..written]);

            return;
        }

        string text = value.ToString(null, CultureInfo.InvariantCulture);
        if (T.IsFinite(value))
            writer.WriteRawValue(text, skipInputValidation: IsJsonNumberText<T>());
        else
            writer.WriteStringValue(text);
    }

    /// <summary>
    /// Writes <paramref name="value" />, whose text may be longer than the stack buffer, as a raw JSON number in the
    /// invariant culture, formatting it into a pooled array.
    /// </summary>
    /// <param name="writer">The writer that receives the value.</param>
    /// <param name="value">The value to write.</param>
    /// <remarks>
    /// The array is sized by <see cref="JsonCompactWriter.MaxLength(BigInteger)" />, so the value is formatted once.
    /// The text is formatted as characters and written through
    /// <see cref="Utf8JsonWriter.WriteRawValue(ReadOnlySpan{char}, bool)" />, which
    /// <see cref="Utf8JsonWriter.WriteRawValue(string, bool)" /> passes a string's characters to, so the bytes written
    /// are the ones the string gave. Text longer than <see cref="JsonCompactWriter.MaxPooledLength" /> is still
    /// formatted as a string.
    /// </remarks>
    private static void WriteLongBigInteger(Utf8JsonWriter writer, BigInteger value)
    {
        long maxLength = JsonCompactWriter.MaxLength(value);
        if (maxLength <= JsonCompactWriter.MaxPooledLength)
        {
            char[] buffer = ArrayPool<char>.Shared.Rent((int)maxLength);
            bool formatted = value.TryFormat(buffer, out int written, default, CultureInfo.InvariantCulture);
            if (formatted)
                writer.WriteRawValue(buffer.AsSpan(0, written), skipInputValidation: true);

            ArrayPool<char>.Shared.Return(buffer);
            if (formatted)
                return;
        }

        writer.WriteRawValue(value.ToString(null, CultureInfo.InvariantCulture), skipInputValidation: true);
    }

    /// <summary>
    /// Returns whether the invariant-culture text of every finite <typeparamref name="T" /> is a JSON number.
    /// </summary>
    /// <typeparam name="T">The numeric type.</typeparam>
    /// <returns>
    /// <see langword="true" /> for the integer types of the BCL, <see cref="BigInteger" />, <see cref="Half" />,
    /// <see cref="float" />, <see cref="double" />, and <see cref="decimal" />; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// <para>
    /// Formatted without a format string, these types write a finite value as an optional minus sign, an integer part
    /// with no leading zero, an optional fraction, and an optional exponent, which is the grammar of a JSON number.
    /// Text of any other type, such as <see cref="char" />, which formats as its character, is still checked, so the
    /// writer goes on rejecting text that is not a JSON value.
    /// </para>
    /// <para>
    /// Skipping the check leaves the writer recording a string token where it would have recorded a number. Every
    /// caller writes a property name or the end of its object next, which replaces that token before the converter
    /// returns, and the writer treats a string and a number alike until then.
    /// </para>
    /// <para>
    /// Each type test is a constant in the code compiled for a value type, so the JIT removes the tests.
    /// </para>
    /// </remarks>
    private static bool IsJsonNumberText<T>() =>
        typeof(T) == typeof(int) || typeof(T) == typeof(long) || typeof(T) == typeof(short) || typeof(T) == typeof(sbyte)
        || typeof(T) == typeof(uint) || typeof(T) == typeof(ulong) || typeof(T) == typeof(ushort) || typeof(T) == typeof(byte)
        || typeof(T) == typeof(nint) || typeof(T) == typeof(nuint) || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
        || typeof(T) == typeof(BigInteger) || typeof(T) == typeof(Half) || typeof(T) == typeof(float)
        || typeof(T) == typeof(double) || typeof(T) == typeof(decimal);
}
