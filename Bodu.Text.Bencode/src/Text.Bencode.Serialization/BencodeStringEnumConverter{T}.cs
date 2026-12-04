// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeStringEnumConverter{T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Bencode.Serialization.Converters;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization;

/// <summary>
/// Produces a converter that serializes the enumeration <typeparamref name="TEnum" /> as a Bencode byte string holding
/// its member name, applying an optional naming policy and honoring <see cref="StringEnumMemberNameAttribute" /> on
/// individual members.
/// </summary>
/// <typeparam name="TEnum">The enumeration type the produced converter handles.</typeparam>
/// <remarks>
/// <para>
/// Unlike the non-generic <see cref="BencodeStringEnumConverter" />, this strongly typed factory can be referenced from
/// a <see cref="ConverterAttribute" /> on a member, property, or the enumeration itself, because it exposes a public
/// parameterless constructor and applies to a single enumeration type. An integer accepted on read must lie within the
/// range of the underlying type of <typeparamref name="TEnum" />; one outside it throws
/// <see cref="BencodeSerializationException" /> rather than being narrowed into that type.
/// </para>
/// <para>
/// Because the enumeration is named at compile time, the factory creates its converter without run-time code
/// generation, and <typeparamref name="TEnum" /> is annotated so that trimming keeps the public fields that hold the
/// members and their <see cref="StringEnumMemberNameAttribute" /> names. The non-generic
/// <see cref="BencodeStringEnumConverter" /> does both at run time, and carries
/// <see cref="RequiresUnreferencedCodeAttribute" /> and <see cref="RequiresDynamicCodeAttribute" /> for it.
/// </para>
/// <para>
/// Names are matched as System.Text.Json's <c>JsonStringEnumConverter</c> matches them. A member's wire name, from
/// <see cref="StringEnumMemberNameAttribute" /> or the naming policy, binds only in its own case; the CLR name of a
/// member the attribute does not rename also binds, in any case, while a renamed member's CLR name does not. A
/// combination of flags is written as the comma-separated wire names of its flags, in the order
/// <see cref="Enum.ToString()" /> lists them, and is read from a list of names in any order, with a trailing comma
/// tolerated; an integer binds, where integers are allowed, only as the whole text.
/// </para>
/// <para>
/// Like System.Text.Json's <c>JsonStringEnumConverter</c> from .NET 9, a converter that does not allow integers throws
/// <see cref="BencodeSerializationException" /> on a Bencode integer, and at a byte string that is not a member's wire
/// name and has an integer in any of its comma-separated parts, such as <c>2</c> or <c>Read, 2</c>. A member whose wire
/// name is an integer's text still reads, because the wire names are matched first. Such a converter also refuses to
/// write a value that is neither a member nor a combination of defined flags, such as an undefined value or a flags
/// value with an undefined bit, and throws <see cref="BencodeSerializationException" /> rather than writing the decimal
/// text it would reject on read.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// [Converter(typeof(BencodeStringEnumConverter<Status>))]
/// public enum Status
/// {
///     Active,
///     OnHold,
/// }
///
/// // Status.OnHold serializes as the byte string 6:OnHold.
///]]>
/// </code>
/// </example>
public sealed class BencodeStringEnumConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] TEnum>
    : BencodeConverterFactory
    where TEnum : struct, Enum
{
    /// <summary>The naming policy applied to member names, or <see langword="null" /> to use member names unchanged.</summary>
    private readonly NamingPolicy? _namingPolicy;

    /// <summary>Whether integer values are allowed: read from a Bencode integer or a byte string that holds one, and written as the decimal text of a value with no name.</summary>
    private readonly bool _allowIntegerValues;

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeStringEnumConverter{TEnum}" /> class that applies no naming
    /// policy and accepts integers on read.
    /// </summary>
    public BencodeStringEnumConverter()
        : this(namingPolicy: null, allowIntegerValues: true)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeStringEnumConverter{TEnum}" /> class with the specified
    /// naming policy and integer-handling behavior.
    /// </summary>
    /// <param name="namingPolicy">
    /// The naming policy applied to member names, or <see langword="null" /> to use member names unchanged.
    /// </param>
    /// <param name="allowIntegerValues">
    /// Whether integer values are allowed: read from a Bencode integer or a byte string that holds one, and written as
    /// the decimal text of a value that is neither a member nor a combination of flags.
    /// </param>
    public BencodeStringEnumConverter(NamingPolicy? namingPolicy, bool allowIntegerValues)
    {
        _namingPolicy = namingPolicy;
        _allowIntegerValues = allowIntegerValues;
    }

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert == typeof(TEnum);

    /// <inheritdoc />
    public override BencodeConverter CreateConverter(Type typeToConvert, BencodeSerializerOptions options) =>
        new EnumConverter<TEnum>(_namingPolicy, _allowIntegerValues);
}
