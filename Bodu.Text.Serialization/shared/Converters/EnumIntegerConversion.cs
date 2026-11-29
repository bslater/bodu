// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EnumIntegerConversion.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Converts between an enumeration value and the integer that carries its underlying value, rejecting an integer
/// outside the range of the enumeration's underlying type rather than narrowing it into that type.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Enum.ToObject(Type, long)" /> keeps only the bits of its argument that the underlying type holds, so it
/// would bind 256 to an enumeration based on <see cref="byte" /> as 0, and -1 to one based on <see cref="ulong" /> as
/// <see cref="ulong.MaxValue" />. Every enumeration converter that accepts an integer reads it through
/// <see cref="ReadInteger{T}(ref FormatReader)" />, which first checks it against the range of the underlying type that
/// <see cref="Enum.GetUnderlyingType(Type)" /> reports. An integer inside that range binds as that value whether or not
/// it names a member.
/// </para>
/// <para>
/// Every enumeration converter that writes an integer writes it through
/// <see cref="WriteInteger{T}(ref FormatWriter, T)" />, which carries a value of an enumeration based on
/// <see cref="ulong" /> above <see cref="long.MaxValue" /> as the format's <see cref="ulong" /> converter carries such
/// a value.
/// </para>
/// <para>
/// A by-name converter that does not allow integer values also turns away a string that holds one on read, and a value
/// it could write only as its decimal text on write, both of which
/// <see cref="ContainsIntegerText(ReadOnlySpan{char})" /> recognizes.
/// </para>
/// </remarks>
internal static class EnumIntegerConversion
{
    /// <summary>The decimal digits, searched for anything else: a search of a range of characters boxes its bounds, about 96 bytes a call, until the framework compiles it again.</summary>
    private static readonly SearchValues<char> s_decimalDigits = SearchValues.Create("0123456789");

    /// <summary>
    /// Reads the integer token under the reader as a value of the enumeration <typeparamref name="T" />.
    /// </summary>
    /// <typeparam name="T">The enumeration type.</typeparam>
    /// <param name="reader">The reader positioned on an integer token.</param>
    /// <returns>The value of <typeparamref name="T" /> whose underlying value is the integer.</returns>
    /// <exception cref="FormatSerializationException">
    /// The integer is outside the range of the underlying type of <typeparamref name="T" />.
    /// </exception>
    /// <remarks>
    /// A Bencode integer may exceed <see cref="long.MaxValue" />, up to <see cref="ulong.MaxValue" />, and only an
    /// enumeration based on <see cref="ulong" /> holds such a value. A TOML or YAML integer token is a signed 64-bit
    /// value. The exception carries the format's diagnostics: Bencode's names the token's start offset, and TOML's and
    /// YAML's take their position and path from the converter that encloses the member.
    /// </remarks>
    internal static T ReadInteger<T>(ref FormatReader reader)
        where T : struct, Enum
    {
#if BENCODE
        if (!reader.TryGetInt64(out long value))
        {
            ulong unsignedValue = reader.GetUInt64();
            if (Type.GetTypeCode(Enum.GetUnderlyingType(typeof(T))) != TypeCode.UInt64)
                throw SerializationThrowHelper.IntegerOutOfRange(ref reader, unsignedValue, typeof(T));

            return (T)Enum.ToObject(typeof(T), unsignedValue);
        }
#else
        long value = reader.GetInt64();
#endif

        if (!IsInUnderlyingRange(typeof(T), value))
        {
#if YAML
            throw new FormatSerializationException(string.Format(
                CultureInfo.CurrentCulture,
                FormatResourceStrings.Op_Invalid_YamlNumberOutOfRange,
                value.ToString(CultureInfo.InvariantCulture),
                typeof(T)));
#else
            throw SerializationThrowHelper.IntegerOutOfRange(ref reader, value, typeof(T));
#endif
        }

        return (T)Enum.ToObject(typeof(T), value);
    }

    /// <summary>
    /// Writes the underlying value of an enumeration value as an integer.
    /// </summary>
    /// <typeparam name="T">The enumeration type.</typeparam>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value to write.</param>
    /// <exception cref="FormatSerializationException">
    /// The format is TOML, and <paramref name="value" />, of an enumeration based on <see cref="ulong" />, is above
    /// <see cref="long.MaxValue" />.
    /// </exception>
    /// <remarks>
    /// Only an enumeration based on <see cref="ulong" /> has values above <see cref="long.MaxValue" />, and each format
    /// writes one as it writes such a <see cref="ulong" /> member. Bencode writes it through the unsigned integer
    /// surface, since a Bencode integer reaches <see cref="ulong.MaxValue" />. YAML, whose writer has only a signed
    /// 64-bit integer surface, writes its invariant text, which reads back as a plain integer. TOML, whose integers are
    /// signed 64-bit, rejects it, with the <see cref="OverflowException" /> as the inner exception.
    /// </remarks>
    internal static void WriteInteger<T>(ref FormatWriter writer, T value)
        where T : struct, Enum
    {
        if (Type.GetTypeCode(Enum.GetUnderlyingType(typeof(T))) != TypeCode.UInt64)
        {
            writer.WriteInteger(Convert.ToInt64(value, CultureInfo.InvariantCulture));
            return;
        }

        ulong unsignedValue = Convert.ToUInt64(value, CultureInfo.InvariantCulture);
#if BENCODE
        writer.WriteInteger(unsignedValue);
#elif YAML
        if (unsignedValue > long.MaxValue)
        {
            writer.WriteString(unsignedValue.ToString(CultureInfo.InvariantCulture));
            return;
        }

        writer.WriteInteger((long)unsignedValue);
#else
        try
        {
            writer.WriteInteger(long.CreateChecked(unsignedValue));
        }
        catch (OverflowException ex)
        {
            string message = string.Format(
                CultureInfo.CurrentCulture,
                FormatResourceStrings.Op_Invalid_IntegerOverflow,
                unsignedValue,
                typeof(long));
            throw new FormatSerializationException(message, ex);
        }
#endif
    }

    /// <summary>
    /// Determines whether the text of an enumeration value holds an integer in any of its comma-separated parts.
    /// </summary>
    /// <param name="text">The text, as a string token carries it or as the runtime formats a value.</param>
    /// <returns>
    /// <see langword="true" /> when a comma-separated part of <paramref name="text" />, once trimmed, is an optional
    /// <c>+</c> or <c>-</c> sign followed by one or more of the digits <c>0</c> to <c>9</c>; otherwise,
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A by-name converter matches a string against the wire names and then parses it with
    /// <see cref="Enum.TryParse{TEnum}(string?, bool, out TEnum)" />, which reads text that is an integer as the value
    /// it holds. A converter that does not allow integer values asks this method between the two, and rejects text that
    /// holds an integer, as System.Text.Json's <c>JsonStringEnumConverter</c> rejects it from .NET 9. Each part is
    /// trimmed of white space and of null characters, which the runtime's integer parsing ignores after the digits, so
    /// no text that the runtime would read as an integer passes. On write the same converter asks it of the text the
    /// runtime formats a value as, which is the value's decimal text exactly when the value is neither a member nor a
    /// combination of defined flags, and refuses to write such a value.
    /// </remarks>
    internal static bool ContainsIntegerText(ReadOnlySpan<char> text)
    {
        while (true)
        {
            int separator = text.IndexOf(',');
            if (IsIntegerPart(separator < 0 ? text : text[..separator]))
                return true;

            if (separator < 0)
                return false;

            text = text[(separator + 1)..];
        }
    }

    /// <summary>
    /// Determines whether the whole text of an enumeration value is an integer, which a by-name converter that allows
    /// integer values reads as the value it holds.
    /// </summary>
    /// <param name="text">The text, as a string token carries it.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="text" />, trimmed of white space, is an optional <c>+</c> or
    /// <c>-</c> sign followed by one or more of the digits <c>0</c> to <c>9</c>; otherwise, <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Unlike <see cref="ContainsIntegerText(ReadOnlySpan{char})" />, which decides what a converter that does not
    /// allow integer values turns away, this method does not trim null characters and does not look inside a list:
    /// System.Text.Json's <c>JsonStringEnumConverter</c> reads an integer only as the whole text, and rejects
    /// <c>1\0</c> and <c>1, 4</c>.
    /// </remarks>
    internal static bool IsIntegerText(ReadOnlySpan<char> text) =>
        IsSignedDigits(text.Trim());

    /// <summary>
    /// Determines whether one comma-separated part of an enumeration value's text is an integer.
    /// </summary>
    /// <param name="part">The part, as it stands between commas.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="part" />, trimmed of white space and null characters, is an
    /// optional <c>+</c> or <c>-</c> sign followed by one or more of the digits <c>0</c> to <c>9</c>; otherwise,
    /// <see langword="false" />.
    /// </returns>
    private static bool IsIntegerPart(ReadOnlySpan<char> part)
    {
        int start = 0;
        int end = part.Length;
        while (start < end && (char.IsWhiteSpace(part[start]) || part[start] == '\0'))
            start++;

        while (end > start && (char.IsWhiteSpace(part[end - 1]) || part[end - 1] == '\0'))
            end--;

        return IsSignedDigits(part[start..end]);
    }

    /// <summary>
    /// Determines whether text is an optional sign followed by one or more decimal digits.
    /// </summary>
    /// <param name="text">The text, already trimmed.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="text" /> is an optional <c>+</c> or <c>-</c> sign followed by one
    /// or more of the digits <c>0</c> to <c>9</c>; otherwise, <see langword="false" />.
    /// </returns>
    private static bool IsSignedDigits(ReadOnlySpan<char> text)
    {
        if (!text.IsEmpty && text[0] is '+' or '-')
            text = text[1..];

        return !text.IsEmpty && !text.ContainsAnyExcept(s_decimalDigits);
    }

    /// <summary>
    /// Determines whether a signed 64-bit integer lies within the range of an enumeration's underlying type.
    /// </summary>
    /// <param name="enumType">The enumeration type.</param>
    /// <param name="value">The integer.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="value" /> lies within the range of the underlying type of
    /// <paramref name="enumType" />; otherwise, <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// An enumeration declared in C# has one of the eight integral types as its underlying type. Any other underlying
    /// type, which only another language can declare, holds no integer here, as System.Text.Json treats it.
    /// </remarks>
    private static bool IsInUnderlyingRange(Type enumType, long value) =>
        Type.GetTypeCode(Enum.GetUnderlyingType(enumType)) switch
        {
            TypeCode.SByte => value is >= sbyte.MinValue and <= sbyte.MaxValue,
            TypeCode.Byte => value is >= byte.MinValue and <= byte.MaxValue,
            TypeCode.Int16 => value is >= short.MinValue and <= short.MaxValue,
            TypeCode.UInt16 => value is >= ushort.MinValue and <= ushort.MaxValue,
            TypeCode.Int32 => value is >= int.MinValue and <= int.MaxValue,
            TypeCode.UInt32 => value is >= uint.MinValue and <= uint.MaxValue,
            TypeCode.Int64 => true,
            TypeCode.UInt64 => value >= 0,
            _ => false,
        };
}
