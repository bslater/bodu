// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IntegerConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#endif

/// <summary>
/// Converts any fixed-width integer type to and from the format's integer token, using checked conversions so a value
/// outside the target type's range - or outside the signed 64-bit surface this converter reads and writes through -
/// surfaces as a serialization error rather than silently wrapping.
/// </summary>
/// <typeparam name="T">The integer type, constrained to <see cref="IBinaryInteger{TSelf}" />.</typeparam>
/// <remarks>
/// The format's integer-converter factory decides which integer types route here; a format with a wider native surface
/// may route some widths to dedicated converters instead. An integer outside the target type's range on read throws
/// through <see cref="SerializationThrowHelper.IntegerOutOfRange" />, with the checked conversion's
/// <see cref="OverflowException" /> as the inner exception. So does a Bencode integer above
/// <see cref="long.MaxValue" />, which the reader accepts as well-formed but which lies beyond the signed 64-bit
/// surface, with no inner exception, since no conversion is attempted; when the target type could hold such an integer,
/// as <see cref="Int128" /> can, the message names the signed 64-bit range in which the member is read rather than the
/// type's range. Bencode's exception carries the integer token's start offset, and TOML's takes its position and path
/// from the converter that encloses the member.
/// </remarks>
internal sealed class IntegerConverter<T>
    : SharedConverter<T>
    where T : IBinaryInteger<T>
{
    /// <inheritdoc />
    /// <remarks>
    /// A value the target type holds converts without a checked conversion: a saturating conversion clamps a value
    /// outside the target's range to its nearest bound, so the value survives the round trip through the target type
    /// unchanged exactly when the checked conversion would succeed. Every failure is raised from a method of its own,
    /// with the same exception as before, so the conversion stays small enough to be inlined into its caller.
    /// </remarks>
    public override T Read(ref FormatReader reader, Type typeToConvert, FormatOptions options)
    {
        if (reader.TokenType != FormatToken.Integer)
            throw NotInteger(ref reader);

#if BENCODE
        // A Bencode integer reaches ulong.MaxValue, so one beyond the signed 64-bit surface this converter reads
        // through is well-formed: it is a value outside the target's range rather than malformed bytes, or, for a
        // target that could hold it, such as Int128, a value outside only the surface, and the message says which.
        if (!reader.TryGetInt64(out long value))
            throw OutsideSignedSurface(ref reader);
#else
        long value = reader.GetInt64();
#endif

        T result = T.CreateSaturating(value);
        if (long.CreateSaturating(result) != value)
            throw OutOfRange(ref reader, value);

        return result;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A width a 64-bit integer holds converts without a check that could fail, so its value is written without the
    /// handler that reports a value beyond that range; each test of <typeparamref name="T" /> is a constant once the
    /// method is compiled for it.
    /// </remarks>
    public override void Write(FormatWriter writer, T value, FormatOptions options)
    {
        if (typeof(T) == typeof(int) || typeof(T) == typeof(long) || typeof(T) == typeof(short) || typeof(T) == typeof(sbyte)
            || typeof(T) == typeof(uint) || typeof(T) == typeof(ushort) || typeof(T) == typeof(byte))
        {
            writer.WriteInteger(long.CreateTruncating(value));
            return;
        }

        WriteChecked(writer, value);
    }

    /// <summary>
    /// Writes a value of a width a 64-bit integer may not hold, reporting one beyond that range.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="value">The value to write.</param>
    /// <exception cref="FormatSerializationException">
    /// Thrown when <paramref name="value" /> lies outside the range of a 64-bit integer.
    /// </exception>
    private static void WriteChecked(FormatWriter writer, T value)
    {
        try
        {
            writer.WriteInteger(long.CreateChecked(value));
        }
        catch (OverflowException ex)
        {
            throw new FormatSerializationException(
                string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_IntegerOverflow, value, typeof(long)),
                ex);
        }
    }

#if BENCODE
    /// <summary>
    /// Determines whether <typeparamref name="T" /> holds an unsigned 64-bit integer exactly.
    /// </summary>
    /// <param name="value">The integer.</param>
    /// <returns>
    /// <see langword="true" /> when <typeparamref name="T" /> holds <paramref name="value" />; otherwise,
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A saturating conversion clamps a value <typeparamref name="T" /> cannot hold to its nearest bound, so the value
    /// survives the round trip through <typeparamref name="T" /> unchanged only when <typeparamref name="T" /> holds
    /// it.
    /// </remarks>
    private static bool CanHold(ulong value) =>
        ulong.CreateSaturating(T.CreateSaturating(value)) == value;

    /// <summary>
    /// Creates the exception reporting that the integer token holds a value beyond the signed 64-bit surface this
    /// converter reads through: outside the target's range, or, for a target that could hold it, outside only the
    /// surface.
    /// </summary>
    /// <param name="reader">The reader positioned on the integer token.</param>
    /// <returns>The exception to throw.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FormatSerializationException OutsideSignedSurface(ref FormatReader reader)
    {
        ulong unsignedValue = reader.GetUInt64();
        if (CanHold(unsignedValue))
        {
            string message = string.Format(
                CultureInfo.CurrentCulture,
                FormatResourceStrings.Op_Invalid_IntegerOutsideSignedSurface,
                unsignedValue,
                typeof(T));
            return new FormatSerializationException(message, reader.TokenStartIndex);
        }

        return SerializationThrowHelper.IntegerOutOfRange(ref reader, unsignedValue, typeof(T));
    }
#endif

    /// <summary>
    /// Creates the exception reporting that the current token is not an integer token.
    /// </summary>
    /// <param name="reader">The reader positioned on the offending token.</param>
    /// <returns>The exception to throw.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FormatSerializationException NotInteger(ref FormatReader reader) =>
        SerializationThrowHelper.ExpectedInteger(ref reader);

    /// <summary>
    /// Creates the exception reporting that an integer lies outside the range of <typeparamref name="T" />, with the
    /// <see cref="OverflowException" /> its checked conversion throws as the inner exception.
    /// </summary>
    /// <param name="reader">The reader positioned on the integer token.</param>
    /// <param name="value">The integer, which <typeparamref name="T" /> does not hold.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    /// The checked conversion is made here, where it throws, so that the inner exception is the one it always was.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static FormatSerializationException OutOfRange(ref FormatReader reader, long value)
    {
        try
        {
            _ = T.CreateChecked(value);
        }
        catch (OverflowException ex)
        {
            return SerializationThrowHelper.IntegerOutOfRange(ref reader, value, typeof(T), ex);
        }

        return SerializationThrowHelper.IntegerOutOfRange(ref reader, value, typeof(T));
    }
}
