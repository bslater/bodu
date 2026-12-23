// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlValue.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;
using Bodu.Text.Toml.Serialization.Converters;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Represents a scalar TOML value within a node tree - one of the eight TOML scalar kinds: a string, a 64-bit integer,
/// a floating-point number, a Boolean, or one of the four date-time kinds.
/// </summary>
/// <remarks>
/// The stored kind is fixed at construction and reported by <see cref="GetValueKind" />. A scalar reads back as the CLR
/// type that matches its kind; an integer additionally reads back as any fixed-width integer type through a checked
/// conversion, and a float reads back as either <see cref="double" /> or <see cref="float" />.
/// <example>
/// <code language="csharp">
///<![CDATA[
/// // Create wraps each TOML scalar kind - including the four native temporal kinds.
/// TomlValue text = TomlValue.Create("orders");
/// TomlValue offset = TomlValue.Create(new DateTimeOffset(2026, 1, 15, 8, 30, 0, TimeSpan.FromHours(10)));
/// TomlValue local = TomlValue.Create(new DateOnly(2026, 1, 15));
/// TomlValue time = TomlValue.Create(new TimeOnly(8, 30));
///
/// var date = local.GetValue<DateOnly>();   // 2026-01-15
///]]>
/// </code>
/// </example>
/// </remarks>
public sealed class TomlValue
    : TomlNode
{
    /// <summary>The kind of scalar this value holds.</summary>
    private readonly TomlValueKind _kind;

    /// <summary>The offset from UTC, in minutes, of an offset date-time value; zero for every other kind.</summary>
    private readonly short _offsetMinutes;

    /// <summary>The payload of every kind but a string, held without boxing: the integer itself, the bits of a float, one or zero for a Boolean, the clock ticks of an offset date-time (its offset is <see cref="_offsetMinutes" />), the whole <see cref="DateTime" /> of a local date-time, kind and daylight-saving flag included, the day number of a local date, and the ticks of a local time.</summary>
    private readonly long _bits;

    /// <summary>The text of a string value, or <see langword="null" /> for every other kind; or, once the value has been given or asked for comments, the <see cref="TomlComments" /> that hold them and the text. Few values have comments, and this keeps the others from growing by a field for them.</summary>
    private object? _content;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlValue" /> class holding the supplied payload.
    /// </summary>
    /// <param name="kind">The scalar kind.</param>
    /// <param name="content">
    /// The text of a string value or <see langword="null" /> for every other kind, or the comments that hold it.
    /// </param>
    /// <param name="bits">The payload of every kind but a string, as <see cref="_bits" /> describes it.</param>
    /// <param name="offsetMinutes">
    /// The offset of an offset date-time value, in minutes; zero for every other kind.
    /// </param>
    private TomlValue(TomlValueKind kind, object? content, long bits, short offsetMinutes)
    {
        _kind = kind;
        _content = content;
        _bits = bits;
        _offsetMinutes = offsetMinutes;
    }

    /// <inheritdoc />
    private protected override TomlComments? Comments =>
        _content as TomlComments;

    /// <summary>
    /// Gets the text of a string value.
    /// </summary>
    /// <value>The text.</value>
    private string Text =>
        _content is string text ? text : ((TomlComments)_content!).Text!;

    /// <summary>
    /// Gets the value of a float.
    /// </summary>
    /// <value>The <see cref="double" /> whose bits <see cref="_bits" /> holds.</value>
    private double FloatValue =>
        BitConverter.Int64BitsToDouble(_bits);

    /// <summary>
    /// Gets the value of a local date-time.
    /// </summary>
    /// <value>The <see cref="DateTime" /> whose 64 bits <see cref="_bits" /> holds, with its kind.</value>
    private DateTime LocalDateTimeValue
    {
        get
        {
            long bits = _bits;
            return Unsafe.As<long, DateTime>(ref bits);
        }
    }

    /// <summary>
    /// Gets the value of an offset date-time.
    /// </summary>
    /// <value>
    /// The <see cref="DateTimeOffset" /> of the clock ticks <see cref="_bits" /> and the offset
    /// <see cref="_offsetMinutes" />.
    /// </value>
    private DateTimeOffset OffsetDateTimeValue =>
        new(_bits, new TimeSpan(_offsetMinutes * TimeSpan.TicksPerMinute));

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied string.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>A new string-valued node.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    public static TomlValue Create(string value)
    {
        ThrowHelper.ThrowIfNull(value);
        return new TomlValue(TomlValueKind.String, value, 0, 0);
    }

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied 64-bit integer.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <returns>A new integer-valued node.</returns>
    public static TomlValue Create(long value) =>
        new(TomlValueKind.Integer, null, value, 0);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied 32-bit integer.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <returns>A new integer-valued node.</returns>
    public static TomlValue Create(int value) =>
        Create((long)value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied floating-point value.
    /// </summary>
    /// <param name="value">The floating-point value.</param>
    /// <returns>A new floating-point node.</returns>
    public static TomlValue Create(double value) =>
        new(TomlValueKind.Float, null, BitConverter.DoubleToInt64Bits(value), 0);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied Boolean value.
    /// </summary>
    /// <param name="value">The Boolean value.</param>
    /// <returns>A new Boolean node.</returns>
    public static TomlValue Create(bool value) =>
        new(TomlValueKind.Boolean, null, value ? 1 : 0, 0);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied offset date-time value.
    /// </summary>
    /// <param name="value">The offset date-time value.</param>
    /// <returns>A new offset-date-time node.</returns>
    public static TomlValue Create(DateTimeOffset value) =>
        new(TomlValueKind.OffsetDateTime, null, value.Ticks, (short)(value.Offset.Ticks / TimeSpan.TicksPerMinute));

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied local date-time value.
    /// </summary>
    /// <param name="value">The local date-time value.</param>
    /// <returns>A new local-date-time node.</returns>
    public static TomlValue Create(DateTime value) =>
        new(TomlValueKind.LocalDateTime, null, Unsafe.As<DateTime, long>(ref value), 0);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied local date value.
    /// </summary>
    /// <param name="value">The local date value.</param>
    /// <returns>A new local-date node.</returns>
    public static TomlValue Create(DateOnly value) =>
        new(TomlValueKind.LocalDate, null, value.DayNumber, 0);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> holding the supplied local time value.
    /// </summary>
    /// <param name="value">The local time value.</param>
    /// <returns>A new local-time node.</returns>
    public static TomlValue Create(TimeOnly value) =>
        new(TomlValueKind.LocalTime, null, value.Ticks, 0);

    /// <inheritdoc />
    public override TomlValueKind GetValueKind() =>
        _kind;

    /// <summary>
    /// Returns the scalar value converted to the requested type.
    /// </summary>
    /// <typeparam name="T">The type to convert the scalar value to.</typeparam>
    /// <returns>The converted scalar value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the stored value cannot be converted to <typeparamref name="T" />.
    /// </exception>
    public new T GetValue<T>()
    {
        if (TryGetValue(out T value))
            return value;

        throw new InvalidOperationException(
            string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_NodeValueConversion, typeof(T), _kind));
    }

    /// <summary>
    /// Attempts to convert the scalar value to the requested type.
    /// </summary>
    /// <typeparam name="T">The type to convert the scalar value to.</typeparam>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the converted value; otherwise the default value of
    /// <typeparamref name="T" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the stored value was converted to <typeparamref name="T" />; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A string value converts to <see cref="string" />; an integer value converts to any fixed-width integer type
    /// through a checked conversion that fails when the value is out of range; a float value converts to
    /// <see cref="double" />, and to <see cref="float" /> rounded to the nearest value, except that a finite value
    /// beyond the <see cref="float" /> range does not convert rather than becoming an infinity; a Boolean value
    /// converts to <see cref="bool" />; and each date-time kind converts to its matching CLR type. Any other
    /// combination of stored kind and requested type yields <see langword="false" />.
    /// </remarks>
    public bool TryGetValue<T>(out T value)
    {
        // Each kind's own type is read without boxing; any other type - object, an interface, a nullable type - is
        // tested against the value boxed, as the stored type would be.
        switch (_kind)
        {
            case TomlValueKind.Integer:
                return TryGetInteger(out value);

            case TomlValueKind.Float when typeof(T) == typeof(float):
            {
                bool narrowed = FloatNarrowing.TryNarrow(FloatValue, out float single);
                value = (T)(object)single;
                return narrowed;
            }

            case TomlValueKind.Float when typeof(T) == typeof(double):
                value = (T)(object)FloatValue;
                return true;

            case TomlValueKind.String when typeof(T) == typeof(string):
                value = (T)(object)Text;
                return true;

            case TomlValueKind.Boolean when typeof(T) == typeof(bool):
                value = (T)(object)(_bits != 0);
                return true;

            case TomlValueKind.OffsetDateTime when typeof(T) == typeof(DateTimeOffset):
                value = (T)(object)OffsetDateTimeValue;
                return true;

            case TomlValueKind.LocalDateTime when typeof(T) == typeof(DateTime):
                value = (T)(object)LocalDateTimeValue;
                return true;

            case TomlValueKind.LocalDate when typeof(T) == typeof(DateOnly):
                value = (T)(object)DateOnly.FromDayNumber((int)_bits);
                return true;

            case TomlValueKind.LocalTime when typeof(T) == typeof(TimeOnly):
                value = (T)(object)new TimeOnly(_bits);
                return true;
        }

        if (ToObject() is T typed)
        {
            value = typed;
            return true;
        }

        value = default!;
        return false;
    }

    /// <inheritdoc />
    public override void WriteTo(Utf8TomlWriter writer)
    {
        if (Comments is not { } comments)
        {
            WriteValue(writer);
            return;
        }

        comments.WriteLeading(writer);
        WriteValue(writer);
        comments.WriteInline(writer);
    }

    /// <inheritdoc />
    public override TomlNode DeepClone() =>
        new TomlValue(_kind, Comments is { } comments ? comments.Clone() : _content, _bits, _offsetMinutes);

    /// <inheritdoc />
    public override string ToString() =>
        _kind switch
        {
            TomlValueKind.String => Text,
            TomlValueKind.Integer => _bits.ToString(CultureInfo.InvariantCulture),
            TomlValueKind.Float => FloatValue.ToString(CultureInfo.InvariantCulture),
            TomlValueKind.Boolean => _bits != 0 ? "true" : "false",
            TomlValueKind.OffsetDateTime => OffsetDateTimeValue.ToString("o", CultureInfo.InvariantCulture),
            TomlValueKind.LocalDateTime => LocalDateTimeValue.ToString("s", CultureInfo.InvariantCulture),
            TomlValueKind.LocalDate => DateOnly.FromDayNumber((int)_bits).ToString("o", CultureInfo.InvariantCulture),
            _ => new TimeOnly(_bits).ToString("o", CultureInfo.InvariantCulture),
        };

    /// <summary>
    /// Determines whether this scalar value is structurally equal to another.
    /// </summary>
    /// <param name="other">The other scalar value.</param>
    /// <returns>
    /// <see langword="true" /> when both values share the same kind and an equal payload; otherwise
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Each kind compares as its CLR type's <see cref="object.Equals(object)" /> does: strings ordinally, a float equal
    /// to itself when it is not a number, an offset date-time by its instant whatever its offset, and a local date-time
    /// by its ticks whatever its kind.
    /// </remarks>
    internal bool ValueEquals(TomlValue other) =>
        _kind == other._kind && _kind switch
        {
            TomlValueKind.String => string.Equals(Text, other.Text, StringComparison.Ordinal),
            TomlValueKind.Float => FloatValue.Equals(other.FloatValue),
            TomlValueKind.OffsetDateTime => OffsetDateTimeValue.Equals(other.OffsetDateTimeValue),
            TomlValueKind.LocalDateTime => LocalDateTimeValue.Equals(other.LocalDateTimeValue),
            _ => _bits == other._bits,
        };

    /// <summary>
    /// Returns the converted integer when the stored integer is in the range of the requested type.
    /// </summary>
    /// <typeparam name="T">The requested type.</typeparam>
    /// <param name="inRange">Whether the stored integer is in the range of <typeparamref name="T" />.</param>
    /// <param name="converted">The stored integer converted, without a check, to <typeparamref name="T" />.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, <paramref name="converted" />; otherwise the default value.
    /// </param>
    /// <returns><paramref name="inRange" />.</returns>
    private static bool Fits<T>(bool inRange, T converted, out T value)
    {
        value = inRange ? converted : default!;
        return inRange;
    }

    /// <inheritdoc />
    private protected override TomlComments EnsureComments()
    {
        object? content = _content;
        if (content is TomlComments comments)
            return comments;

        // The text moves into the object that takes its place, so a thread that reads the value finds it in either.
        var created = new TomlComments { Text = (string?)content };
        object? found = Interlocked.CompareExchange(ref _content, created, content);
        return ReferenceEquals(found, content) ? created : (TomlComments)found!;
    }

    /// <summary>
    /// Writes the value without its comments.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <exception cref="ArgumentException">Thrown when a string contains an unpaired surrogate.</exception>
    private void WriteValue(Utf8TomlWriter writer)
    {
        switch (_kind)
        {
            case TomlValueKind.String:
                writer.WriteString(Text);
                break;

            case TomlValueKind.Integer:
                writer.WriteInteger(_bits);
                break;

            case TomlValueKind.Float:
                writer.WriteFloat(FloatValue);
                break;

            case TomlValueKind.Boolean:
                writer.WriteBoolean(_bits != 0);
                break;

            case TomlValueKind.OffsetDateTime:
                writer.WriteOffsetDateTime(OffsetDateTimeValue);
                break;

            case TomlValueKind.LocalDateTime:
                writer.WriteLocalDateTime(LocalDateTimeValue);
                break;

            case TomlValueKind.LocalDate:
                writer.WriteLocalDate(DateOnly.FromDayNumber((int)_bits));
                break;

            default:
                writer.WriteLocalTime(new TimeOnly(_bits));
                break;
        }
    }

    /// <summary>
    /// Returns the value boxed as the CLR type of its kind.
    /// </summary>
    /// <returns>
    /// The <see cref="string" />, or the boxed <see cref="long" />, <see cref="double" />, <see cref="bool" />,
    /// <see cref="DateTimeOffset" />, <see cref="DateTime" />, <see cref="DateOnly" /> or <see cref="TimeOnly" />.
    /// </returns>
    private object ToObject() =>
        _kind switch
        {
            TomlValueKind.String => Text,
            TomlValueKind.Integer => _bits,
            TomlValueKind.Float => FloatValue,
            TomlValueKind.Boolean => _bits != 0,
            TomlValueKind.OffsetDateTime => OffsetDateTimeValue,
            TomlValueKind.LocalDateTime => LocalDateTimeValue,
            TomlValueKind.LocalDate => DateOnly.FromDayNumber((int)_bits),
            _ => new TimeOnly(_bits),
        };

    /// <summary>
    /// Attempts to convert the stored integer to the requested type through a checked conversion.
    /// </summary>
    /// <typeparam name="T">The requested type.</typeparam>
    /// <param name="value">When this method returns <see langword="true" />, the converted value.</param>
    /// <returns>
    /// <see langword="true" /> when <typeparamref name="T" /> is a supported integer type and the value is in range.
    /// </returns>
    /// <remarks>
    /// The fixed-width integer types are converted without boxing; any other type, an enumeration among them, is
    /// converted through its type code, as an enumeration of an integer type converts.
    /// </remarks>
    private bool TryGetInteger<T>(out T value)
    {
        long integer = _bits;
        if (typeof(T) == typeof(long))
        {
            value = (T)(object)integer;
            return true;
        }

        if (typeof(T) == typeof(int))
            return Fits(integer is >= int.MinValue and <= int.MaxValue, (T)(object)(int)integer, out value);

        if (typeof(T) == typeof(uint))
            return Fits(integer is >= 0 and <= uint.MaxValue, (T)(object)(uint)integer, out value);

        if (typeof(T) == typeof(ulong))
            return Fits(integer >= 0, (T)(object)(ulong)integer, out value);

        if (typeof(T) == typeof(short))
            return Fits(integer is >= short.MinValue and <= short.MaxValue, (T)(object)(short)integer, out value);

        if (typeof(T) == typeof(ushort))
            return Fits(integer is >= ushort.MinValue and <= ushort.MaxValue, (T)(object)(ushort)integer, out value);

        if (typeof(T) == typeof(sbyte))
            return Fits(integer is >= sbyte.MinValue and <= sbyte.MaxValue, (T)(object)(sbyte)integer, out value);

        if (typeof(T) == typeof(byte))
            return Fits(integer is >= byte.MinValue and <= byte.MaxValue, (T)(object)(byte)integer, out value);

        try
        {
            object? boxed = Type.GetTypeCode(typeof(T)) switch
            {
                TypeCode.SByte => checked((sbyte)integer),
                TypeCode.Byte => checked((byte)integer),
                TypeCode.Int16 => checked((short)integer),
                TypeCode.UInt16 => checked((ushort)integer),
                TypeCode.Int32 => checked((int)integer),
                TypeCode.UInt32 => checked((uint)integer),
                TypeCode.Int64 => integer,
                TypeCode.UInt64 => checked((ulong)integer),
                _ => null,
            };

            if (boxed is null)
            {
                value = default!;
                return false;
            }

            value = (T)boxed;
            return true;
        }
        catch (OverflowException)
        {
            value = default!;
            return false;
        }
    }
}
