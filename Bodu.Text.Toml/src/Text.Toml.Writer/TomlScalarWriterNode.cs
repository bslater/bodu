// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlScalarWriterNode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Represents a scalar value buffered in the <see cref="Utf8TomlWriter" /> value tree, pairing the value with the
/// <see cref="TomlTokenType" /> that selects how it is formatted.
/// </summary>
/// <remarks>
/// A string is held as itself; every other kind is packed into 64 bits, as the reader's rows pack them, so that no
/// scalar is boxed: an integer as itself, a float as its bit pattern, a Boolean as one or zero, a date-time or time as
/// its ticks (with an offset date-time's offset in whole minutes beside them), and a date as its day number.
/// </remarks>
internal sealed class TomlScalarWriterNode
    : TomlWriterNode
{
    /// <summary>The string value of a string scalar; otherwise <see langword="null" />.</summary>
    private readonly string? _text;

    /// <summary>The packed value of a scalar of any other kind.</summary>
    private readonly long _bits;

    /// <summary>The UTC offset of an offset date-time, in whole minutes; otherwise zero.</summary>
    private readonly short _offsetMinutes;

    /// <summary>The styles the scalar was given, two bits each and the first lowest, or zero when it was given none.</summary>
    private byte _styles;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlScalarWriterNode" /> class.
    /// </summary>
    /// <param name="tokenType">The token type that classifies the scalar.</param>
    /// <param name="text">The string value of a string scalar; otherwise <see langword="null" />.</param>
    /// <param name="bits">The packed value of a scalar of any other kind.</param>
    /// <param name="offsetMinutes">The UTC offset of an offset date-time, in whole minutes; otherwise zero.</param>
    private TomlScalarWriterNode(TomlTokenType tokenType, string? text, long bits, short offsetMinutes)
    {
        TokenType = tokenType;
        _text = text;
        _bits = bits;
        _offsetMinutes = offsetMinutes;
    }

    /// <summary>
    /// Gets the token type that classifies the scalar and selects its TOML formatting.
    /// </summary>
    /// <value>The scalar's token type.</value>
    internal TomlTokenType TokenType { get; }

    /// <summary>
    /// Gets the styles the scalar was given, two bits each and the first lowest.
    /// </summary>
    /// <value>
    /// The values of <see cref="TomlStringStyle" /> for a string and of <see cref="TomlIntegerFormat" /> for an
    /// integer, or zero when it was given none.
    /// </value>
    /// <remarks>
    /// The scalar is written in the first of them that can hold it, since text that is given one style and then another
    /// takes the second only where it did not take the first.
    /// </remarks>
    internal int Styles => _styles;

    /// <summary>
    /// Creates a string scalar.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromString(string value) =>
        new(TomlTokenType.String, value, 0, 0);

    /// <summary>
    /// Creates a string scalar written in a form of its own.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <param name="style">The form.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromString(string value, TomlStringStyle style)
    {
        TomlScalarWriterNode node = FromString(value);
        node._styles = (byte)style;
        return node;
    }

    /// <summary>
    /// Creates an integer scalar.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromInt64(long value) =>
        new(TomlTokenType.Integer, null, value, 0);

    /// <summary>
    /// Creates an integer scalar written in a base of its own.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <param name="format">The base.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromInt64(long value, TomlIntegerFormat format)
    {
        TomlScalarWriterNode node = FromInt64(value);
        node._styles = (byte)format;
        return node;
    }

    /// <summary>
    /// Creates a floating-point scalar.
    /// </summary>
    /// <param name="value">The floating-point value.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromDouble(double value) =>
        new(TomlTokenType.Float, null, BitConverter.DoubleToInt64Bits(value), 0);

    /// <summary>
    /// Creates a Boolean scalar.
    /// </summary>
    /// <param name="value">The Boolean value.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromBoolean(bool value) =>
        new(TomlTokenType.Boolean, null, value ? 1L : 0L, 0);

    /// <summary>
    /// Creates an offset date-time scalar.
    /// </summary>
    /// <param name="value">The offset date-time value.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromDateTimeOffset(DateTimeOffset value) =>
        new(TomlTokenType.OffsetDateTime, null, value.Ticks, (short)(value.Offset.Ticks / TimeSpan.TicksPerMinute));

    /// <summary>
    /// Creates a local date-time scalar.
    /// </summary>
    /// <param name="value">The local date-time value, whose kind the TOML form does not carry.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromDateTime(DateTime value) =>
        new(TomlTokenType.LocalDateTime, null, value.Ticks, 0);

    /// <summary>
    /// Creates a local date scalar.
    /// </summary>
    /// <param name="value">The local date value.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromDateOnly(DateOnly value) =>
        new(TomlTokenType.LocalDate, null, value.DayNumber, 0);

    /// <summary>
    /// Creates a local time scalar.
    /// </summary>
    /// <param name="value">The local time value.</param>
    /// <returns>The scalar node.</returns>
    internal static TomlScalarWriterNode FromTimeOnly(TimeOnly value) =>
        new(TomlTokenType.LocalTime, null, value.Ticks, 0);

    /// <summary>
    /// Gives a string or an integer the style of something it is in, which applies where those it has already do not.
    /// </summary>
    /// <param name="stringStyle">The style of a string.</param>
    /// <param name="integerFormat">The base of an integer.</param>
    internal void AddStyle(TomlStringStyle stringStyle, TomlIntegerFormat integerFormat)
    {
        int style = TokenType switch
        {
            TomlTokenType.String => (int)stringStyle,
            TomlTokenType.Integer => (int)integerFormat,
            _ => 0,
        };

        // There are three styles other than the default, so with none twice they always have room.
        int shift = 0;
        while ((_styles >> shift) != 0)
        {
            if (((_styles >> shift) & 3) == style)
                return;

            shift += 2;
        }

        _styles |= (byte)(style << shift);
    }

    /// <summary>
    /// Gets the value of a string scalar.
    /// </summary>
    /// <returns>The string value.</returns>
    internal string AsString() =>
        _text!;

    /// <summary>
    /// Gets the value of an integer scalar.
    /// </summary>
    /// <returns>The integer value.</returns>
    internal long AsInt64() =>
        _bits;

    /// <summary>
    /// Gets the value of a floating-point scalar.
    /// </summary>
    /// <returns>The floating-point value.</returns>
    internal double AsDouble() =>
        BitConverter.Int64BitsToDouble(_bits);

    /// <summary>
    /// Gets the value of a Boolean scalar.
    /// </summary>
    /// <returns>The Boolean value.</returns>
    internal bool AsBoolean() =>
        _bits != 0;

    /// <summary>
    /// Gets the value of an offset date-time scalar.
    /// </summary>
    /// <returns>The offset date-time, with the clock time and offset it was written with.</returns>
    internal DateTimeOffset AsDateTimeOffset() =>
        new(_bits, new TimeSpan(0, _offsetMinutes, 0));

    /// <summary>
    /// Gets the value of a local date-time scalar.
    /// </summary>
    /// <returns>The local date-time, of unspecified kind.</returns>
    internal DateTime AsDateTime() =>
        new(_bits, DateTimeKind.Unspecified);

    /// <summary>
    /// Gets the value of a local date scalar.
    /// </summary>
    /// <returns>The local date.</returns>
    internal DateOnly AsDateOnly() =>
        DateOnly.FromDayNumber((int)_bits);

    /// <summary>
    /// Gets the value of a local time scalar.
    /// </summary>
    /// <returns>The local time.</returns>
    internal TimeOnly AsTimeOnly() =>
        new(_bits);
}
