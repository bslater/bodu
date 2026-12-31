// ---------------------------------------------------------------------------------------------------------------
// <copyright file="UnfillableCollections.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Creates the collections that cannot be created empty and then filled: the framework's immutable, frozen and
/// read-only collections, and the set interfaces, which name no type to create.
/// </summary>
/// <remarks>
/// The factories ask about a type here only once it is none of those they create and fill, and the converters create
/// one of these collections only through here, so that the assemblies that hold them are loaded, and their code
/// compiled, by a program that uses one and by no other.
/// </remarks>
internal static class UnfillableCollections
{
    /// <summary>The strategy that creates each collection type, by its generic definition.</summary>
    private static readonly Dictionary<Type, CollectionStrategy> s_collections = new()
    {
        [typeof(ImmutableArray<>)] = CollectionStrategy.ImmutableArray,
        [typeof(ArraySegment<>)] = CollectionStrategy.ArraySegment,
        [typeof(ISet<>)] = CollectionStrategy.HashSet,
        [typeof(IReadOnlySet<>)] = CollectionStrategy.HashSet,
        [typeof(ImmutableList<>)] = CollectionStrategy.ImmutableList,
        [typeof(IImmutableList<>)] = CollectionStrategy.ImmutableList,
        [typeof(ImmutableHashSet<>)] = CollectionStrategy.ImmutableHashSet,
        [typeof(IImmutableSet<>)] = CollectionStrategy.ImmutableHashSet,
        [typeof(ImmutableSortedSet<>)] = CollectionStrategy.ImmutableSortedSet,
        [typeof(ImmutableQueue<>)] = CollectionStrategy.ImmutableQueue,
        [typeof(IImmutableQueue<>)] = CollectionStrategy.ImmutableQueue,
        [typeof(ImmutableStack<>)] = CollectionStrategy.ImmutableStack,
        [typeof(IImmutableStack<>)] = CollectionStrategy.ImmutableStack,
        [typeof(FrozenSet<>)] = CollectionStrategy.FrozenSet,
        [typeof(ReadOnlyCollection<>)] = CollectionStrategy.ReadOnlyCollection,
        [typeof(ReadOnlyObservableCollection<>)] = CollectionStrategy.ReadOnlyObservableCollection,
#if NET9_0_OR_GREATER
        [typeof(ReadOnlySet<>)] = CollectionStrategy.ReadOnlySet,
#endif
    };

    /// <summary>The strategy that creates each dictionary type, by its generic definition.</summary>
    private static readonly Dictionary<Type, DictionaryStrategy> s_dictionaries = new()
    {
        [typeof(ImmutableDictionary<,>)] = DictionaryStrategy.ImmutableDictionary,
        [typeof(IImmutableDictionary<,>)] = DictionaryStrategy.ImmutableDictionary,
        [typeof(ImmutableSortedDictionary<,>)] = DictionaryStrategy.ImmutableSortedDictionary,
        [typeof(FrozenDictionary<,>)] = DictionaryStrategy.FrozenDictionary,
        [typeof(ReadOnlyDictionary<,>)] = DictionaryStrategy.ReadOnlyDictionary,
    };

    /// <summary>
    /// Determines whether a type is a collection created here and, if so, how.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="strategy">When this method returns <see langword="true" />, the strategy that creates it.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="type" /> is one of the collections; otherwise, a type derived from
    /// one of them included, <see langword="false" />.
    /// </returns>
    internal static bool TryGetStrategy(Type type, out CollectionStrategy strategy)
    {
        strategy = default;
        return type.IsGenericType && s_collections.TryGetValue(type.GetGenericTypeDefinition(), out strategy);
    }

    /// <summary>
    /// Determines whether a type is a dictionary created here and, if so, how.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="strategy">When this method returns <see langword="true" />, the strategy that creates it.</param>
    /// <returns>
    /// <see langword="true" /> when <paramref name="type" /> is one of the dictionaries; otherwise, a type derived from
    /// one of them included, <see langword="false" />.
    /// </returns>
    internal static bool TryGetStrategy(Type type, out DictionaryStrategy strategy)
    {
        strategy = default;
        return type.IsGenericType && s_dictionaries.TryGetValue(type.GetGenericTypeDefinition(), out strategy);
    }

    /// <summary>
    /// Creates the converter of a value type that wraps an array.
    /// </summary>
    /// <param name="strategy">
    /// <see cref="CollectionStrategy.ImmutableArray" /> or <see cref="CollectionStrategy.ArraySegment" />.
    /// </param>
    /// <param name="elementType">The element type.</param>
    /// <param name="elementConverter">The converter for the element type.</param>
    /// <returns>The converter.</returns>
    [RequiresUnreferencedCode(FormatTrimming.RequiresUnreferencedCodeMessage)]
    [RequiresDynamicCode(FormatTrimming.RequiresDynamicCodeMessage)]
    internal static FormatConverter CreateArrayConverter(CollectionStrategy strategy, Type elementType, FormatConverter elementConverter)
    {
        Type definition = strategy == CollectionStrategy.ImmutableArray ? typeof(ImmutableArrayConverter<>) : typeof(ArraySegmentConverter<>);
        return (FormatConverter)Activator.CreateInstance(definition.MakeGenericType(elementType), elementConverter)!;
    }

    /// <summary>
    /// Creates a collection from its elements.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="strategy">The strategy <see cref="TryGetStrategy(Type, out CollectionStrategy)" /> gave.</param>
    /// <param name="items">The elements, in document order, which the collection does not keep.</param>
    /// <returns>The collection.</returns>
    internal static object Create<T>(CollectionStrategy strategy, List<T> items) =>
        strategy switch
        {
            CollectionStrategy.HashSet => new HashSet<T>(items),
            CollectionStrategy.ImmutableList => ImmutableList.CreateRange(items),
            CollectionStrategy.ImmutableHashSet => ImmutableHashSet.CreateRange(items),
            CollectionStrategy.ImmutableSortedSet => ImmutableSortedSet.CreateRange(items),
            CollectionStrategy.ImmutableQueue => ImmutableQueue.CreateRange(items),
            CollectionStrategy.ImmutableStack => ImmutableStack.CreateRange(items),
            CollectionStrategy.FrozenSet => items.ToFrozenSet(),
            CollectionStrategy.ReadOnlyObservableCollection => new ReadOnlyObservableCollection<T>(new ObservableCollection<T>(items)),
#if NET9_0_OR_GREATER
            CollectionStrategy.ReadOnlySet => new ReadOnlySet<T>(new HashSet<T>(items)),
#endif
            _ => new ReadOnlyCollection<T>(items.ToArray()),
        };

    /// <summary>
    /// Creates a dictionary from its entries.
    /// </summary>
    /// <typeparam name="TKey">The key type.</typeparam>
    /// <typeparam name="TValue">The value type.</typeparam>
    /// <param name="strategy">The strategy <see cref="TryGetStrategy(Type, out DictionaryStrategy)" /> gave.</param>
    /// <param name="entries">The entries, which a <see cref="ReadOnlyDictionary{TKey, TValue}" /> wraps.</param>
    /// <returns>The dictionary.</returns>
    internal static object Create<TKey, TValue>(DictionaryStrategy strategy, Dictionary<TKey, TValue> entries)
        where TKey : notnull =>
        strategy switch
        {
            DictionaryStrategy.ImmutableDictionary => ImmutableDictionary.CreateRange(entries),
            DictionaryStrategy.ImmutableSortedDictionary => ImmutableSortedDictionary.CreateRange(entries),
            DictionaryStrategy.FrozenDictionary => entries.ToFrozenDictionary(),
            _ => new ReadOnlyDictionary<TKey, TValue>(entries),
        };
}
