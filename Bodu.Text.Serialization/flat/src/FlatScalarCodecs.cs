// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatScalarCodecs.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace Bodu.Text.Serialization;

/// <summary>
/// Creates and shares the typed codec of each scalar type the line formats convert, one
/// <see cref="FlatScalarCodec{T}" /> per type.
/// </summary>
/// <remarks>
/// The codecs follow the conversions of <see cref="InvariantScalarCodec" /> kind by kind: a number parses with the
/// styles <see cref="Convert.ChangeType(object?, Type, IFormatProvider?)" /> or the codec's own case gives it and is
/// written in its general invariant form; a date or time parses leniently and is written in its round-trip form; an
/// enumeration parses by name or number, ignoring case; and a <see cref="Uri" /> is left to the string-based codec for
/// reading. The codec of a <see cref="Nullable{T}" /> wraps the codec of the type it makes nullable.
/// </remarks>
internal static partial class FlatScalarCodecs
{
    /// <summary>The message describing why creating a codec requires dynamic code.</summary>
    private const string RequiresDynamicCodeMessage = "The codec of an enumeration or a nullable type is a generic type made at run time.";

    /// <summary>The number styles <see cref="Convert.ChangeType(object?, Type, IFormatProvider?)" /> parses a floating-point number with.</summary>
    private const NumberStyles FloatStyles = NumberStyles.Float | NumberStyles.AllowThousands;

    /// <summary>The codec of each scalar type met, by type.</summary>
    private static readonly ConcurrentDictionary<Type, object> s_codecs = new();

    /// <summary>The ASCII characters <see cref="char.IsWhiteSpace(char)" /> accepts: a space, and the control characters from tab to carriage return.</summary>
    private static readonly SearchValues<byte> s_asciiWhiteSpace = SearchValues.Create(" \t\n\v\f\r"u8);

    /// <summary>
    /// Gets the codec of a scalar type, creating it the first time the type is met.
    /// </summary>
    /// <typeparam name="T">The scalar type, or a <see cref="Nullable{T}" /> of one.</typeparam>
    /// <param name="kind">
    /// The scalar kind of <typeparamref name="T" />, as <see cref="InvariantScalarCodec.Classify(Type)" /> gives it.
    /// </param>
    /// <returns>The codec, shared with every other caller.</returns>
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    internal static FlatScalarCodec<T> Get<T>(FlatScalarKind kind) =>
        (FlatScalarCodec<T>)s_codecs.GetOrAdd(typeof(T), static (type, kind) => Create(type, kind), kind);

    /// <summary>
    /// Creates the codec of a scalar type.
    /// </summary>
    /// <param name="type">The scalar type, or a <see cref="Nullable{T}" /> of one.</param>
    /// <param name="kind">The scalar kind of <paramref name="type" />.</param>
    /// <returns>The codec, a <see cref="FlatScalarCodec{T}" /> of <paramref name="type" />.</returns>
    [RequiresDynamicCode(RequiresDynamicCodeMessage)]
    private static object Create(Type type, FlatScalarKind kind)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            object inner = s_codecs.GetOrAdd(underlying, static (type, kind) => Create(type, kind), kind);
            return Activator.CreateInstance(typeof(NullableCodec<>).MakeGenericType(underlying), inner, kind == FlatScalarKind.Char)!;
        }

        return kind switch
        {
            FlatScalarKind.String => new StringCodec(),
            FlatScalarKind.Boolean => new BooleanCodec(),
            FlatScalarKind.Char => new CharCodec(),
            FlatScalarKind.ConvertibleNumber => CreateConvertibleNumber(type),
            FlatScalarKind.NativeInteger => new NumberCodec<nint>(NumberStyles.Integer),
            FlatScalarKind.NativeUnsignedInteger => new NumberCodec<nuint>(NumberStyles.Integer),
            FlatScalarKind.Int128 => new NumberCodec<Int128>(NumberStyles.Integer),
            FlatScalarKind.UInt128 => new NumberCodec<UInt128>(NumberStyles.Integer),
            FlatScalarKind.Half => new NumberCodec<Half>(FloatStyles),
            FlatScalarKind.BigInteger => new NumberCodec<BigInteger>(NumberStyles.Integer),
            FlatScalarKind.Enum => Activator.CreateInstance(typeof(EnumCodec<>).MakeGenericType(type))!,
            FlatScalarKind.Guid => new ParsableCodec<Guid>(configurationFormat: null, delimitedFormat: null),
            FlatScalarKind.DateTime => new DateTimeCodec(),
            FlatScalarKind.DateTimeOffset => new DateTimeOffsetCodec(),
            FlatScalarKind.DateOnly => new ParsableCodec<DateOnly>(configurationFormat: null, delimitedFormat: "O"),
            FlatScalarKind.TimeOnly => new ParsableCodec<TimeOnly>(configurationFormat: "O", delimitedFormat: "O"),
            FlatScalarKind.TimeSpan => new ParsableCodec<TimeSpan>(configurationFormat: null, delimitedFormat: "c"),
            FlatScalarKind.Uri => new UriCodec(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    /// <summary>
    /// Creates the codec of a number <see cref="IConvertible" /> converts, with the styles
    /// <see cref="Convert.ChangeType(object?, Type, IFormatProvider?)" /> parses its type with.
    /// </summary>
    /// <param name="type">
    /// The number type: <see cref="sbyte" />, <see cref="byte" />, <see cref="short" />, <see cref="ushort" />,
    /// <see cref="int" />, <see cref="uint" />, <see cref="long" />, <see cref="ulong" />, <see cref="float" />,
    /// <see cref="double" /> or <see cref="decimal" />.
    /// </param>
    /// <returns>The codec.</returns>
    /// <remarks>
    /// <see cref="Convert" /> parses an integer with <see cref="NumberStyles.Integer" />, a <see cref="float" /> or a
    /// <see cref="double" /> with <see cref="NumberStyles.Float" /> and <see cref="NumberStyles.AllowThousands" />, and
    /// a <see cref="decimal" /> with <see cref="NumberStyles.Number" />.
    /// </remarks>
    private static object CreateConvertibleNumber(Type type) =>
        Type.GetTypeCode(type) switch
        {
            TypeCode.SByte => new NumberCodec<sbyte>(NumberStyles.Integer),
            TypeCode.Byte => new NumberCodec<byte>(NumberStyles.Integer),
            TypeCode.Int16 => new NumberCodec<short>(NumberStyles.Integer),
            TypeCode.UInt16 => new NumberCodec<ushort>(NumberStyles.Integer),
            TypeCode.Int32 => new NumberCodec<int>(NumberStyles.Integer),
            TypeCode.UInt32 => new NumberCodec<uint>(NumberStyles.Integer),
            TypeCode.Int64 => new NumberCodec<long>(NumberStyles.Integer),
            TypeCode.UInt64 => new NumberCodec<ulong>(NumberStyles.Integer),
            TypeCode.Single => new NumberCodec<float>(FloatStyles),
            TypeCode.Double => new NumberCodec<double>(FloatStyles),
            TypeCode.Decimal => new NumberCodec<decimal>(NumberStyles.Number),
            _ => throw new ArgumentOutOfRangeException(nameof(type)),
        };
}
