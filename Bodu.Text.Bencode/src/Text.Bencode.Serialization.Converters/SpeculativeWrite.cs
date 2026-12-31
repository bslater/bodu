// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SpeculativeWrite.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Bodu.Text.Bencode.Serialization.Metadata;
using Bodu.Text.Serialization;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Decides which members and converters may take part in a speculative write, in which dictionaries are written with
/// their keys in canonical order rather than in the order their members are declared.
/// </summary>
/// <remarks>
/// <para>
/// Writing values in another order shows only through code of the caller's - a property getter, a converter, a
/// serialization callback, an enumerator, an equality - and through which of two failures is met first. A speculative
/// write therefore admits only what runs no code of the caller's and fails only through the write state, which turns a
/// failure into an abandoned speculative write; the value is then written again in declaration order, which meets the
/// failure, or the code, exactly where it always has.
/// </para>
/// <para>
/// What can be decided from types is decided here, once per type and options. The container converters decide the rest
/// as they write, from the runtime value: a collection or dictionary of a type whose enumeration is not the framework's
/// own, an element of no value, or a value with a serialization callback abandons the write before any of it runs.
/// </para>
/// </remarks>
[RequiresUnreferencedCode(BencodeTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(BencodeTrimming.RequiresDynamicCodeMessage)]
internal static class SpeculativeWrite
{
    /// <summary>
    /// Determines whether a member is written without code of the caller's running: it is read without running any, its
    /// converter writes it without running any, and deciding whether it is omitted runs none.
    /// </summary>
    /// <param name="property">The member.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns><see langword="true" /> when the member may be written speculatively.</returns>
    internal static bool IsWrittenWithoutCallerCode(PropertyMetadata property, BencodeSerializerOptions options)
    {
        if (!property.IsReadWithoutCallerCode || !Supports(property.Converter, options))
            return false;

        // Omitting a member whose value is its type's default compares the value with that default through the value's
        // own Equals, which is the caller's code unless the type is one of the framework's.
        IgnoreCondition effective = property.ConditionalIgnore ?? options.DefaultIgnoreCondition;
        return effective != IgnoreCondition.WhenWritingDefault || !property.PropertyType.IsValueType || HasFrameworkEquality(property.PropertyType);
    }

    /// <summary>
    /// Determines whether a converter takes part in speculative writes: its write runs no code of the caller's and
    /// fails only by abandoning the speculative write, or, for a container, it checks what it writes as it writes it.
    /// </summary>
    /// <param name="converter">The converter.</param>
    /// <param name="options">The serializer options that resolved it.</param>
    /// <returns><see langword="true" /> when the converter may write speculatively.</returns>
    internal static bool Supports(BencodeConverter converter, BencodeSerializerOptions options)
    {
        switch (converter)
        {
            case StringConverter:
            case ByteArrayConverter:
            case MemoryByteConverter:
            case ReadOnlyMemoryByteConverter:
            case UInt64Converter:
            case UInt128Converter:
            case UIntPtrConverter:
                return true;
        }

        Type type = converter.GetType();
        if (!type.IsGenericType)
            return false;

        Type definition = type.GetGenericTypeDefinition();
        if (definition == typeof(IntegerConverter<>) || definition == typeof(EnumConverter<>))
            return true;

        // A nullable member is written by the converter the options resolve for its underlying type, which the
        // nullable converter's factory resolved, and so cached, when it was created. A deferred converter stands for the
        // one the options resolve for the same type.
        if (definition == typeof(NullableConverter<>) || definition == typeof(DeferredConverter<>))
            return Supports(options.GetConverter(type.GetGenericArguments()[0]), options);

        return definition == typeof(CollectionConverter<,>) || definition == typeof(DictionaryConverter<,,>) || definition == typeof(ObjectConverter<>);
    }

    /// <summary>
    /// Determines whether a value type's equality is the framework's own: a primitive, an enumeration, one of the
    /// framework's other numeric types, or a nullable of one.
    /// </summary>
    /// <param name="type">The value type.</param>
    /// <returns><see langword="true" /> when comparing values of the type runs no code of the caller's.</returns>
    private static bool HasFrameworkEquality(Type type)
    {
        Type underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying.IsPrimitive
            || underlying.IsEnum
            || underlying == typeof(decimal)
            || underlying == typeof(Int128)
            || underlying == typeof(UInt128)
            || underlying == typeof(BigInteger);
    }
}
