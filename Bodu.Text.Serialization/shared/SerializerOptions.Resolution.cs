// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SerializerOptions.Resolution.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Bodu.Text.Serialization;

#if BENCODE
namespace Bodu.Text.Bencode;

public sealed partial class BencodeSerializerOptions
#elif TOML
namespace Bodu.Text.Toml;

public sealed partial class TomlSerializerOptions
#elif YAML
namespace Bodu.Text.Yaml;

public sealed partial class YamlSerializerOptions
#endif
{
    /// <summary>The collection types whose converters the thread is creating, the innermost linked to the rest, or <see langword="null" /> when it is creating none.</summary>
    [ThreadStatic]
    private static ContainerInProgress? s_containerInProgress;

    /// <summary>The cache of concrete converters resolved per type.</summary>
    private readonly ConcurrentDictionary<Type, FormatConverter> _converterCache = new();

    /// <summary>The cache of resolved type metadata.</summary>
    private readonly ConcurrentDictionary<Type, Serialization.Metadata.TypeMetadata> _metadataCache = new();

    /// <summary>The frozen snapshot of user converters captured when the options became read-only, or <see langword="null" /> while mutable.</summary>
    private FormatConverter[]? _frozenConverters;

    /// <summary>The type of the document root the serializer last wrote or read, with the converter resolved for it, or <see langword="null" /> before the first.</summary>
    private Tuple<Type, FormatConverter>? _lastRoot;

    /// <summary>The pairs of each type of document root the serializer has written or read and the converter resolved for it, which <see cref="_lastRoot" /> takes its value from; created by the first.</summary>
    private ConcurrentDictionary<Type, Tuple<Type, FormatConverter>>? _roots;

    /// <summary>
    /// Gets a value indicating whether the options have become read-only.
    /// </summary>
    /// <value>
    /// <see langword="true" /> once the options have been used or frozen; otherwise <see langword="false" />.
    /// </value>
    public bool IsReadOnly => _frozenConverters is not null;

    /// <summary>
    /// Resolves the converter that handles the specified type, applying the type-level converter attribute, the
    /// registered converters, and finally the built-in converters, in that order.
    /// </summary>
    /// <param name="typeToConvert">The type to resolve a converter for.</param>
    /// <returns>The concrete converter for the type.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="typeToConvert" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="NotSupportedException">Thrown when no converter handles the type.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a type-level converter attribute names a type that is not a converter or that has no public
    /// parameterless constructor, or when the converter a factory creates cannot convert the type.
    /// </exception>
    /// <remarks>
    /// The first call makes the options read-only, as <see cref="MakeReadOnly" /> does, so their settings and converter
    /// list can no longer change. The resolved converter is cached per type.
    /// </remarks>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    public FormatConverter GetConverter(Type typeToConvert)
    {
        ThrowHelper.ThrowIfNull(typeToConvert);

        MakeReadOnly();

        // The state overload avoids allocating a delegate per call on cache hits.
        return _converterCache.GetOrAdd(typeToConvert, static (type, self) => self.ResolveConverter(type), this);
    }

    /// <summary>
    /// Resolves the converter that a collection's converter, which is being created, reads and writes its elements or
    /// values with.
    /// </summary>
    /// <param name="containerType">The collection type.</param>
    /// <param name="elementType">The type of its elements, or of its values when it is a dictionary.</param>
    /// <returns>
    /// The converter <see cref="GetConverter" /> returns for <paramref name="elementType" />; or, when resolving it led
    /// back to <paramref name="containerType" />, one that resolves it when a value is read or written.
    /// </returns>
    /// <exception cref="NotSupportedException">Thrown when no converter handles the type.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a type-level converter attribute names a type that is not a converter or that has no public
    /// parameterless constructor, or when the converter a factory creates cannot convert the type.
    /// </exception>
    /// <remarks>
    /// A type can hold collections of its own type, as <c>class Tree : List&lt;Tree&gt;</c> does, and then its
    /// converter needs itself. Only such a type is given a deferred converter, so the others are written and read as
    /// directly as if there were none.
    /// </remarks>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    internal FormatConverter GetElementConverter(Type containerType, Type elementType)
    {
        ContainerInProgress? outer = s_containerInProgress;
        for (ContainerInProgress? container = outer; container is not null; container = container.Outer)
        {
            if (container.Type == containerType && ReferenceEquals(container.Options, this))
                return (FormatConverter)Activator.CreateInstance(typeof(Serialization.Converters.DeferredConverter<>).MakeGenericType(elementType), this)!;
        }

        s_containerInProgress = new ContainerInProgress(this, containerType, outer);
        try
        {
            return GetConverter(elementType);
        }
        finally
        {
            s_containerInProgress = outer;
        }
    }

    /// <summary>
    /// Attempts to get the converter already resolved for the specified type, without resolving one.
    /// </summary>
    /// <param name="typeToConvert">The type whose converter to get.</param>
    /// <param name="converter">
    /// When this method returns <see langword="true" />, the converter <see cref="GetConverter" /> returns for the
    /// type.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when a converter for the type has been resolved; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// The lookup reads the cache alone, so it runs no converter, factory or attribute code and leaves the options as
    /// they are.
    /// </remarks>
    internal bool TryGetResolvedConverter(Type typeToConvert, [NotNullWhen(true)] out FormatConverter? converter) =>
        _converterCache.TryGetValue(typeToConvert, out converter);

    /// <summary>
    /// Resolves the converter for the type of a value the serializer writes or reads at the document root, as
    /// <see cref="GetConverter" /> resolves it, looking it up only when the type differs from the last root.
    /// </summary>
    /// <param name="typeToConvert">The type of the document root.</param>
    /// <returns>The concrete converter for the type: the one <see cref="GetConverter" /> returns for it.</returns>
    /// <exception cref="NotSupportedException">Thrown when no converter handles the type.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a type-level converter attribute names a type that is not a converter or that has no public
    /// parameterless constructor, or when the converter a factory creates cannot convert the type.
    /// </exception>
    /// <remarks>
    /// The options cache the converter they resolve for a type and return it on every later call, so the converter
    /// remembered for the last root is the one a lookup would return. Each type's pair is made once, so calls that
    /// alternate between root types allocate nothing once each type has been asked for, and a thread that reads the
    /// pair while another replaces it sees one consistent pair. A type no converter handles is looked up, and fails,
    /// every time. The serializer makes the options read-only before it asks, as the lookup would.
    /// </remarks>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    internal FormatConverter GetRootConverter(Type typeToConvert)
    {
        Tuple<Type, FormatConverter>? last = _lastRoot;
        if (last is not null && ReferenceEquals(last.Item1, typeToConvert))
            return last.Item2;

        ConcurrentDictionary<Type, Tuple<Type, FormatConverter>> roots = _roots ?? InitializeRoots();
        if (!roots.TryGetValue(typeToConvert, out last))
            last = roots.GetOrAdd(typeToConvert, Tuple.Create(typeToConvert, GetConverter(typeToConvert)));

        _lastRoot = last;
        return last.Item2;
    }

    /// <summary>
    /// Freezes the options so their settings can no longer change, capturing the converter list. Called automatically
    /// before the first serialization or deserialization.
    /// </summary>
    public void MakeReadOnly() =>
        _frozenConverters ??= [.. Converters];

    /// <summary>
    /// Gets the cached metadata describing how the specified type maps to the format's keyed structure.
    /// </summary>
    /// <param name="type">The type to describe.</param>
    /// <returns>The type metadata.</returns>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    internal Serialization.Metadata.TypeMetadata GetTypeMetadata(Type type) =>
        _metadataCache.GetOrAdd(type, static (t, self) => Serialization.Metadata.MetadataResolver.Resolve(t, self), this);

    /// <summary>
    /// Instantiates the converter named by a converter attribute and adapts it to the target type.
    /// </summary>
    /// <param name="converterType">The converter type to instantiate.</param>
    /// <param name="targetType">The type the converter must handle.</param>
    /// <returns>The concrete converter.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="converterType" /> is not a converter type, lacks a public parameterless constructor,
    /// or cannot convert <paramref name="targetType" />.
    /// </exception>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    internal FormatConverter InstantiateConverter(Type converterType, Type targetType)
    {
        if (!typeof(FormatConverter).IsAssignableFrom(converterType))
            throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Arg_Invalid_ConverterAttributeType, converterType));

        if (converterType.GetConstructor(Type.EmptyTypes) is null)
            throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Arg_Invalid_ConverterNoParameterlessCtor, converterType));

        var converter = (FormatConverter)Activator.CreateInstance(converterType)!;
        return Materialize(converter, targetType);
    }

    /// <summary>
    /// Resolves the converter for a type without consulting the cache.
    /// </summary>
    /// <param name="type">The type to resolve a converter for.</param>
    /// <returns>The concrete converter.</returns>
    /// <exception cref="NotSupportedException">Thrown when no converter handles the type.</exception>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    private FormatConverter ResolveConverter(Type type)
    {
        ConverterAttribute? attribute = type.GetCustomAttribute<ConverterAttribute>(inherit: false);
        if (attribute is not null)
            return InstantiateConverter(attribute.ConverterType, type);

        foreach (FormatConverter converter in _frozenConverters!)
        {
            if (converter.CanConvert(type))
                return Materialize(converter, type);
        }

        foreach (FormatConverter converter in Serialization.Converters.DefaultConverters.Converters)
        {
            if (converter.CanConvert(type))
                return Materialize(converter, type);
        }

        throw new NotSupportedException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_NotSupported_NoConverter, type));
    }

    /// <summary>
    /// Resolves a converter to a concrete converter, invoking a factory when necessary.
    /// </summary>
    /// <param name="converter">The converter or factory to materialize.</param>
    /// <param name="type">The type to convert.</param>
    /// <returns>A concrete (non-factory) converter for the type.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a factory produces a converter that cannot convert the type.
    /// </exception>
    private FormatConverter Materialize(FormatConverter converter, Type type)
    {
        if (converter is not FormatConverterFactory factory)
            return converter;

        FormatConverter created = factory.CreateConverter(type, this);
        return !created.CanConvert(type)
            ? throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, FormatResourceStrings.Op_Invalid_ConverterCannotConvert, created.GetType(), type))
            : created;
    }

    /// <summary>
    /// Creates the map of the document roots written or read, once, keeping the map another thread created first.
    /// </summary>
    /// <returns>The map.</returns>
    private ConcurrentDictionary<Type, Tuple<Type, FormatConverter>> InitializeRoots()
    {
        _ = Interlocked.CompareExchange(ref _roots, new ConcurrentDictionary<Type, Tuple<Type, FormatConverter>>(), null);
        return _roots!;
    }

    /// <summary>
    /// Throws when the options have become read-only.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the options are read-only.</exception>
    internal void VerifyMutable()
    {
        if (IsReadOnly)
            throw new InvalidOperationException(FormatResourceStrings.Op_Invalid_OptionsReadOnly);
    }
}
