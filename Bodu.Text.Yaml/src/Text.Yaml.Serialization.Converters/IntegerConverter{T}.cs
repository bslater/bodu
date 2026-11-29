// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IntegerConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Converts a fixed-width integer type to and from a YAML integer scalar, rejecting a non-integral or out-of-range
/// source rather than silently truncating it. A null scalar reads as the type default.
/// </summary>
/// <typeparam name="T">The integral type.</typeparam>
/// <remarks>
/// A float source is accepted only when it carries an integral value, or unconditionally (with truncation) under
/// <see cref="YamlNumberHandling.AllowFloatToInteger" />. A value above <see cref="long.MaxValue" /> - an unsigned
/// 64-bit, native-sized unsigned, or 128-bit value - writes as its invariant text, and a 128-bit value below
/// <see cref="long.MinValue" /> does the same: the scalar re-reads as a string and converts back exactly, because the
/// writer's integer surface is signed 64-bit.
/// </remarks>
internal sealed class IntegerConverter<T>
    : YamlConverter<T>
    where T : struct
{
    /// <inheritdoc />
    /// <remarks>
    /// An integer scalar whose value <typeparamref name="T" /> holds converts directly, to the value parsing its
    /// invariant text gives; any other scalar is converted from its text, so a value out of range fails as it always
    /// did.
    /// </remarks>
    public override T Read(ref Utf8YamlReader reader, Type typeToConvert, YamlSerializerOptions options)
    {
        if (reader.TokenType == YamlTokenType.Null)
            return default;

        if (reader.TokenType == YamlTokenType.Integer && TryFromInt64(reader.GetInt64(), out T integer))
            return integer;

        if (reader.TokenType == YamlTokenType.Float)
        {
            double d = reader.GetDouble();
            if (options.NumberHandling == YamlNumberHandling.AllowFloatToInteger)
                return FromDouble(Math.Truncate(d));

            if (!double.IsFinite(d) || Math.Floor(d) != d)
            {
                throw new YamlSerializationException(string.Format(
                    CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlFloatNotIntegral, d.ToString(CultureInfo.InvariantCulture)));
            }
        }

        string text = ScalarCoercion.ReaderScalarText(ref reader);
        try
        {
            return FromText(text);
        }
        catch (OverflowException ex)
        {
            throw new YamlSerializationException(
                string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlNumberOutOfRange, text, typeof(T)),
                ex);
        }
    }

    /// <inheritdoc />
    public override void Write(Utf8YamlWriter writer, T value, YamlSerializerOptions options)
    {
        // The widths that fit the writer's signed 64-bit integer surface are written directly. Each test is of the type
        // the converter is compiled for, so it folds to a constant and the value reaches the writer without being
        // boxed, which Convert.ToInt64 would do.
        if (typeof(T) == typeof(int))
        {
            writer.WriteInteger((int)(object)value);
            return;
        }

        if (typeof(T) == typeof(long))
        {
            writer.WriteInteger((long)(object)value);
            return;
        }

        if (typeof(T) == typeof(short))
        {
            writer.WriteInteger((short)(object)value);
            return;
        }

        if (typeof(T) == typeof(uint))
        {
            writer.WriteInteger((uint)(object)value);
            return;
        }

        if (typeof(T) == typeof(ushort))
        {
            writer.WriteInteger((ushort)(object)value);
            return;
        }

        if (typeof(T) == typeof(byte))
        {
            writer.WriteInteger((byte)(object)value);
            return;
        }

        if (typeof(T) == typeof(sbyte))
        {
            writer.WriteInteger((sbyte)(object)value);
            return;
        }

        // The widths whose range exceeds the writer's signed 64-bit integer surface fall back to invariant text,
        // and the native-sized types are not IConvertible, so both route around Convert.ToInt64.
        switch (value)
        {
            case ulong unsigned:
                WriteInt64OrText(writer, unsigned <= long.MaxValue, (long)unsigned, unsigned.ToString(CultureInfo.InvariantCulture));
                return;

            case nuint nativeUnsigned:
                WriteInt64OrText(writer, nativeUnsigned <= long.MaxValue, (long)nativeUnsigned, nativeUnsigned.ToString(CultureInfo.InvariantCulture));
                return;

            case nint native:
                writer.WriteInteger(native);
                return;

            case Int128 wide:
                WriteInt64OrText(writer, wide >= long.MinValue && wide <= long.MaxValue, (long)wide, wide.ToString(CultureInfo.InvariantCulture));
                return;

            case UInt128 wideUnsigned:
                WriteInt64OrText(writer, wideUnsigned <= (ulong)long.MaxValue, (long)wideUnsigned, wideUnsigned.ToString(CultureInfo.InvariantCulture));
                return;

            default:
                writer.WriteInteger(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                return;
        }
    }

    /// <summary>
    /// Writes the value as a YAML integer when it fits the writer's signed 64-bit surface, or as its invariant text
    /// otherwise.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="fits">Whether the value fits the signed 64-bit range.</param>
    /// <param name="integer">
    /// The value narrowed to 64 bits, meaningful only when <paramref name="fits" /> is <see langword="true" />.
    /// </param>
    /// <param name="text">The value's invariant text, written when the value does not fit.</param>
    private static void WriteInt64OrText(Utf8YamlWriter writer, bool fits, long integer, string text)
    {
        if (fits)
            writer.WriteInteger(integer);
        else
            writer.WriteString(text);
    }

    /// <summary>
    /// Converts the scalar's invariant text to <typeparamref name="T" />, routing the widths
    /// <see cref="Convert.ChangeType(object, Type)" /> cannot produce through their own parsers.
    /// </summary>
    /// <param name="text">The scalar text.</param>
    /// <returns>The converted value.</returns>
    private static T FromText(string text)
    {
        if (typeof(T) == typeof(Int128))
            return (T)(object)Int128.Parse(text, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(UInt128))
            return (T)(object)UInt128.Parse(text, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(nint))
            return (T)(object)nint.Parse(text, CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(nuint))
            return (T)(object)nuint.Parse(text, CultureInfo.InvariantCulture);

        return (T)Convert.ChangeType(text, typeof(T), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Attempts to convert an integer scalar's value to <typeparamref name="T" /> without formatting it as text, when
    /// <typeparamref name="T" /> holds it.
    /// </summary>
    /// <param name="value">The scalar's value.</param>
    /// <param name="result">When this method returns <see langword="true" />, the converted value.</param>
    /// <returns>
    /// <see langword="true" /> when <typeparamref name="T" /> holds <paramref name="value" />, which is when
    /// <see cref="FromText(string)" /> of its invariant text returns it; otherwise <see langword="false" />, when the
    /// caller converts the text and reports the value out of range as it always did.
    /// </returns>
    /// <remarks>
    /// Each comparison with <c>typeof(T)</c> is a constant once the method is compiled for <typeparamref name="T" />,
    /// so the cast through <see cref="object" /> boxes nothing.
    /// </remarks>
    private static bool TryFromInt64(long value, out T result)
    {
        result = default;
        if (typeof(T) == typeof(long))
            result = (T)(object)value;
        else if (typeof(T) == typeof(int) && value is >= int.MinValue and <= int.MaxValue)
            result = (T)(object)(int)value;
        else if (typeof(T) == typeof(short) && value is >= short.MinValue and <= short.MaxValue)
            result = (T)(object)(short)value;
        else if (typeof(T) == typeof(sbyte) && value is >= sbyte.MinValue and <= sbyte.MaxValue)
            result = (T)(object)(sbyte)value;
        else if (typeof(T) == typeof(ulong) && value >= 0)
            result = (T)(object)(ulong)value;
        else if (typeof(T) == typeof(uint) && value is >= uint.MinValue and <= uint.MaxValue)
            result = (T)(object)(uint)value;
        else if (typeof(T) == typeof(ushort) && value is >= ushort.MinValue and <= ushort.MaxValue)
            result = (T)(object)(ushort)value;
        else if (typeof(T) == typeof(byte) && value is >= byte.MinValue and <= byte.MaxValue)
            result = (T)(object)(byte)value;
        else if (typeof(T) == typeof(Int128))
            result = (T)(object)(Int128)value;
        else if (typeof(T) == typeof(UInt128) && value >= 0)
            result = (T)(object)(UInt128)value;
        else if (typeof(T) == typeof(nint) && value >= nint.MinValue && value <= nint.MaxValue)
            result = (T)(object)(nint)value;
        else if (typeof(T) == typeof(nuint) && value >= 0 && (ulong)value <= nuint.MaxValue)
            result = (T)(object)(nuint)value;
        else
            return false;

        return true;
    }

    /// <summary>
    /// Converts a truncated float source to <typeparamref name="T" /> under
    /// <see cref="YamlNumberHandling.AllowFloatToInteger" />, using checked generic-math creation for the widths
    /// <see cref="Convert.ChangeType(object, Type)" /> cannot produce.
    /// </summary>
    /// <param name="truncated">The truncated float value.</param>
    /// <returns>The converted value.</returns>
    private static T FromDouble(double truncated)
    {
        if (typeof(T) == typeof(Int128))
            return (T)(object)Int128.CreateChecked(truncated);
        if (typeof(T) == typeof(UInt128))
            return (T)(object)UInt128.CreateChecked(truncated);
        if (typeof(T) == typeof(nint))
            return (T)(object)nint.CreateChecked(truncated);
        if (typeof(T) == typeof(nuint))
            return (T)(object)nuint.CreateChecked(truncated);

        return (T)Convert.ChangeType(truncated, typeof(T), CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    internal override bool WritesScalar => true;
}
