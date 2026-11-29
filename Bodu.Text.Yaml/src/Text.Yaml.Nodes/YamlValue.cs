// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlValue.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Nodes;

/// <summary>
/// Represents a scalar node in a mutable YAML document object model.
/// </summary>
/// <remarks>
/// An integer, floating-point or Boolean scalar holds its value unboxed. It is boxed only when it is asked for as an
/// object, once, and the same box serves every later request, so every request for the value as an object returns the
/// same instance.
/// </remarks>
public sealed class YamlValue
    : YamlNode
{
    /// <summary>The value of an integer or Boolean scalar, or the raw bits of a floating-point one; zero for a string scalar.</summary>
    private readonly long _bits;

    /// <summary>The kind of the scalar value.</summary>
    private readonly YamlValueKind _kind;

    /// <summary>The value of a string scalar; for another scalar, its value boxed, once it has been asked for as an object, and <see langword="null" /> until then.</summary>
    private object? _reference;

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlValue" /> class as a string scalar.
    /// </summary>
    /// <param name="value">The string value.</param>
    private YamlValue(string value)
    {
        _reference = value;
        _kind = YamlValueKind.String;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlValue" /> class as an integer, floating-point or Boolean
    /// scalar.
    /// </summary>
    /// <param name="bits">The integer or Boolean value, or the raw bits of the floating-point value.</param>
    /// <param name="kind">The value kind.</param>
    private YamlValue(long bits, YamlValueKind kind)
    {
        _bits = bits;
        _kind = kind;
    }

    /// <summary>
    /// Gets the kind of the scalar value.
    /// </summary>
    /// <value>The value kind.</value>
    public YamlValueKind ValueKind => _kind;

    /// <summary>
    /// Gets the scalar value as an object: the string of a string scalar, or the boxed value of another scalar, boxed
    /// by the first call and returned by every call after it.
    /// </summary>
    /// <value>
    /// The value as an object, or <see langword="null" /> for a string scalar created from a null string.
    /// </value>
    private object? Value
    {
        get
        {
            if (_kind == YamlValueKind.String)
                return _reference;

            object? box = Volatile.Read(ref _reference);
            if (box is not null)
                return box;

            object created = _kind switch
            {
                YamlValueKind.Integer => _bits,
                YamlValueKind.Float => BitConverter.Int64BitsToDouble(_bits),
                _ => _bits != 0,
            };

            // Two threads asking at once agree on one box, so the value is always the same object.
            return Interlocked.CompareExchange(ref _reference, created, null) ?? created;
        }
    }

    /// <summary>
    /// Creates a string scalar.
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>The scalar node.</returns>
    public static YamlValue Create(string value) => new(value);

    /// <summary>
    /// Creates an integer scalar.
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <returns>The scalar node.</returns>
    public static YamlValue Create(long value) => new(value, YamlValueKind.Integer);

    /// <summary>
    /// Creates a floating-point scalar.
    /// </summary>
    /// <param name="value">The floating-point value.</param>
    /// <returns>The scalar node.</returns>
    public static YamlValue Create(double value) => new(BitConverter.DoubleToInt64Bits(value), YamlValueKind.Float);

    /// <summary>
    /// Creates a boolean scalar.
    /// </summary>
    /// <param name="value">The boolean value.</param>
    /// <returns>The scalar node.</returns>
    public static YamlValue Create(bool value) => new(value ? 1L : 0L, YamlValueKind.Boolean);

    /// <summary>
    /// Gets the scalar value converted to the requested type.
    /// </summary>
    /// <typeparam name="T">The desired value type.</typeparam>
    /// <returns>The converted value.</returns>
    /// <exception cref="InvalidOperationException">
    /// The value cannot be converted to <typeparamref name="T" />.
    /// </exception>
    public T GetValue<T>()
    {
        // The value read as its own type needs no box; every other request is answered from the value as an object.
        if (typeof(T) == typeof(long) && _kind == YamlValueKind.Integer)
            return (T)(object)_bits;

        if (typeof(T) == typeof(double) && _kind == YamlValueKind.Float)
            return (T)(object)BitConverter.Int64BitsToDouble(_bits);

        if (typeof(T) == typeof(bool) && _kind == YamlValueKind.Boolean)
            return (T)(object)(_bits != 0);

        object? value = Value;
        if (value is T typed)
            return typed;

        try
        {
            if (typeof(T) == typeof(string))
                return (T)(object)ToScalarString();

            return (T)Convert.ChangeType(value!, typeof(T), CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
        {
            throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, YamlResourceStrings.Op_Invalid_YamlValueConversion, typeof(T)), ex);
        }
    }

    /// <inheritdoc />
    public override void WriteTo(Utf8YamlWriter writer)
    {
        switch (_kind)
        {
            case YamlValueKind.String:
                writer.WriteString((string)_reference!);
                break;
            case YamlValueKind.Integer:
                writer.WriteInteger(_bits);
                break;
            case YamlValueKind.Float:
                writer.WriteDouble(BitConverter.Int64BitsToDouble(_bits));
                break;
            case YamlValueKind.Boolean:
                writer.WriteBoolean(_bits != 0);
                break;
            default:
                writer.WriteNull();
                break;
        }
    }

    /// <summary>
    /// Produces the canonical string form of the scalar.
    /// </summary>
    /// <returns>The scalar text.</returns>
    private string ToScalarString() => _kind switch
    {
        YamlValueKind.String => (string)_reference!,
        YamlValueKind.Integer => _bits.ToString(CultureInfo.InvariantCulture),
        YamlValueKind.Float => BitConverter.Int64BitsToDouble(_bits).ToString(CultureInfo.InvariantCulture),
        YamlValueKind.Boolean => _bits != 0 ? "true" : "false",
        _ => string.Empty,
    };
}
