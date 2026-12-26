// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ObjectConverterFactory.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
#if BENCODE
using Bodu.Text.Bencode.Serialization.Metadata;
#elif TOML
using Bodu.Text.Toml.Serialization.Metadata;
#elif YAML
using Bodu.Text.Yaml.Serialization.Metadata;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Produces an <see cref="ObjectConverter{T}" /> for a plain class or struct that no more specific converter handles.
/// This is the catch-all converter, consulted last.
/// </summary>
/// <remarks>
/// <para>
/// The factory deliberately declines primitive and special scalar types - <see cref="decimal" />, enumerations,
/// interfaces, abstract types, delegates, reflection types such as <see cref="Type" />, pointers, and (for a format
/// without native mappings for them) the well-known framework scalar types - so that an unsupported type surfaces as a
/// missing-converter error rather than being mapped to a keyed container of its incidental public properties, which
/// would lose data or recurse on self-referential members. <see cref="object" /> has a dedicated built-in converter
/// earlier in the resolution order, so its rejection here is unreachable through the default list and guards only
/// against a reordering.
/// </para>
/// <para>
/// A type that enumerates its elements or entries, and has no member the object converter could set, is described by
/// them alone: mapped as an object it would be written as its incidental properties, such as its count, so the factory
/// produces an <see cref="EntriesConverter{T, TEntries}" /> for it. A model that enumerates and has members to set is
/// mapped by its members, as any other is.
/// </para>
/// </remarks>
[RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
[RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
internal sealed class ObjectConverterFactory
    : FormatConverterFactory
{
#if BENCODE
    /// <summary>The well-known framework scalar types that have no native Bencode mapping. They expose public properties the object converter would otherwise treat as dictionary entries, so the factory declines them and lets the serializer report a missing-converter error rather than emitting a lossy dictionary.</summary>
    private static readonly HashSet<Type> s_unsupportedScalars =
    [
        typeof(DateTime),
        typeof(DateTimeOffset),
        typeof(TimeSpan),
        typeof(DateOnly),
        typeof(TimeOnly),
        typeof(Guid),
        typeof(Uri),
        typeof(Version),
        typeof(Half),
    ];
#endif

    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert)
    {
        ThrowHelper.ThrowIfNull(typeToConvert);

        if (typeToConvert.IsPrimitive || typeToConvert.IsEnum || typeToConvert.IsAbstract || typeToConvert.IsArray || IsUnsupportedObjectType(typeToConvert))
            return false;

        if (typeToConvert == typeof(decimal) || typeToConvert == typeof(object) || typeToConvert == typeof(string))
            return false;

#if BENCODE
        if (s_unsupportedScalars.Contains(typeToConvert))
            return false;
#endif

        if (Nullable.GetUnderlyingType(typeToConvert) is not null)
            return false;

        return typeToConvert.IsClass || typeToConvert.IsValueType;
    }

    /// <summary>
    /// Determines whether a type is one that no built-in converter maps: a delegate, a reflection type (a
    /// <see cref="MemberInfo" />, such as <see cref="Type" />), a pointer, a <see langword="ref" /> struct, or a
    /// <see cref="Memory{T}" /> or <see cref="ReadOnlyMemory{T}" /> of anything but the bytes some formats map.
    /// </summary>
    /// <param name="type">The type to test.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="type" /> is one of those types; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Such a type is not a plain class or struct. Mapped as an object, a delegate would be written as its target and
    /// method and a reflection type as its reflection surface, neither of which reads back, so it is declined and
    /// resolving it fails with a <see cref="NotSupportedException" /> naming the type, unless a converter of the
    /// caller's own claims it.
    /// </remarks>
    internal static bool IsUnsupportedObjectType(Type type) =>
        type.IsPointer
            || type.IsFunctionPointer
            || type.IsByRefLike
            || typeof(Delegate).IsAssignableFrom(type)
            || typeof(MemberInfo).IsAssignableFrom(type)
            || (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Memory<>) || type.GetGenericTypeDefinition() == typeof(ReadOnlyMemory<>)));

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">
    /// Thrown when <paramref name="typeToConvert" /> is a value tuple and fields are not included, since a value tuple
    /// has nothing but fields.
    /// </exception>
    public override FormatConverter CreateConverter(Type typeToConvert, FormatOptions options)
    {
        ThrowHelper.ThrowIfNull(typeToConvert);
        ThrowHelper.ThrowIfNull(options);

        if (typeToConvert.IsValueType && !options.IncludeFields && typeof(ITuple).IsAssignableFrom(typeToConvert))
            throw new NotSupportedException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_NotSupported_NoConverter, typeToConvert));

        Type? dictionary = DictionaryConverterFactory.FindSupportedDictionaryInterface(typeToConvert, out _);
        if ((dictionary ?? CollectionConverterFactory.FindEnumerableInterface(typeToConvert)) is { } entries && !MetadataResolver.HasBindableMember(typeToConvert, options))
            return (FormatConverter)Activator.CreateInstance(typeof(EntriesConverter<,>).MakeGenericType(typeToConvert, entries), [dictionary is not null])!;

        Type converterType = typeof(ObjectConverter<>).MakeGenericType(typeToConvert);
        return (FormatConverter)Activator.CreateInstance(converterType)!;
    }
}
