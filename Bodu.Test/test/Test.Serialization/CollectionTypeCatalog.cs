// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionTypeCatalog.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;

namespace Bodu.Test.Serialization;

/// <summary>
/// The collection types a serializer cannot create and fill: interfaces of sets, and the framework's immutable, frozen
/// and read-only collections; the types that hold collections of their own type; and the collections of pairs. Each row
/// is a value of one, for the tests of every serializer.
/// </summary>
/// <remarks>
/// The entries of a dictionary are given in the order of their keys, which Bencode writes them in.
/// </remarks>
public static class CollectionTypeCatalog
{
    /// <summary>
    /// Gets a row for every type a serializer reads and writes.
    /// </summary>
    /// <value>The rows.</value>
    public static IEnumerable<object[]> ReadAndWritten =>
        [.. SequencesOf("of numbers", 3, 1, 2), .. SequencesOf<int>("with no element"), .. SequencesOf("of strings", "b", "a"),
            .. SequencesOf("of objects", new CollectionElement { Name = "a", Number = 1 }, new CollectionElement { Name = "b", Number = 2 }),
            .. OtherSequences(), .. SelfReferencing(), .. PairCollections(),
            .. DictionariesOf("by string", KeyValuePair.Create("a", 1), KeyValuePair.Create("b", 2)), .. DictionariesOf<string, int>("with no entry"),
            .. DictionariesOf("by number", KeyValuePair.Create(-1, "y"), KeyValuePair.Create(7, "x")),
            .. DictionariesOf("of objects", KeyValuePair.Create("k", new CollectionElement { Name = "a", Number = 1 }))];

    /// <summary>
    /// Gets a row for types a serializer writes as their elements or entries, but has no way to create.
    /// </summary>
    /// <value>The rows.</value>
    public static IEnumerable<object[]> WrittenOnly
    {
        get
        {
            yield return Sequence("BlockingCollection<int>", static items => new BlockingCollection<int>(new ConcurrentQueue<int>(items)), 3, 1, 2);
            yield return Sequence("a class of the program's own", static items => new ReadOnlyBag(items), 3, 1, 2);
            yield return Sequence("a struct of the program's own", static items => new ReadOnlyRun(items.First(), items.Count()), 1, 2, 3);
            yield return Sequence("a class derived from ReadOnlyCollection<int>", static items => new ReadOnlyNumbers(items), 3, 1, 2);
            yield return Sequence("a class derived from List<int>", static items => new SizedNumbers(items), 3, 1, 2);
            yield return Map("a dictionary of the program's own", static entries => new ReadOnlyMap(entries), KeyValuePair.Create("a", 1), KeyValuePair.Create("b", 2));
        }
    }

    /// <summary>
    /// Creates the rows of the sequence and set types for one kind of element.
    /// </summary>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <param name="kind">What the collections hold.</param>
    /// <param name="items">The elements.</param>
    /// <returns>The rows.</returns>
    private static IEnumerable<object[]> SequencesOf<T>(string kind, params T[] items)
    {
        yield return Sequence($"ISet<T> {kind}", static items => (ISet<T>)new HashSet<T>(items), items);
        yield return Sequence($"IReadOnlySet<T> {kind}", static items => (IReadOnlySet<T>)new HashSet<T>(items), items);
        yield return Sequence($"ImmutableArray<T> {kind}", static items => ImmutableArray.CreateRange(items), items);
        yield return Sequence($"ImmutableList<T> {kind}", static items => ImmutableList.CreateRange(items), items);
        yield return Sequence($"IImmutableList<T> {kind}", static items => (IImmutableList<T>)ImmutableList.CreateRange(items), items);
        yield return Sequence($"ImmutableHashSet<T> {kind}", static items => ImmutableHashSet.CreateRange(items), items);
        yield return Sequence($"IImmutableSet<T> {kind}", static items => (IImmutableSet<T>)ImmutableHashSet.CreateRange(items), items);
        yield return Sequence($"ImmutableQueue<T> {kind}", static items => ImmutableQueue.CreateRange(items), items);
        yield return Sequence($"IImmutableQueue<T> {kind}", static items => (IImmutableQueue<T>)ImmutableQueue.CreateRange(items), items);
        yield return Sequence($"ImmutableStack<T> {kind}", static items => ImmutableStack.CreateRange(items), items);
        yield return Sequence($"IImmutableStack<T> {kind}", static items => (IImmutableStack<T>)ImmutableStack.CreateRange(items), items);
        yield return Sequence($"FrozenSet<T> {kind}", static items => items.ToFrozenSet(), items);
        yield return Sequence($"ReadOnlyCollection<T> {kind}", static items => new ReadOnlyCollection<T>([.. items]), items);
        yield return Sequence($"ReadOnlyObservableCollection<T> {kind}", static items => new ReadOnlyObservableCollection<T>([.. items]), items);
#if NET9_0_OR_GREATER
        yield return Sequence($"ReadOnlySet<T> {kind}", static items => new ReadOnlySet<T>(new HashSet<T>(items)), items);
#endif
    }

    /// <summary>
    /// Creates the rows of the types tested with one kind of element or two.
    /// </summary>
    /// <returns>The rows.</returns>
    private static IEnumerable<object[]> OtherSequences()
    {
        yield return Sequence("ImmutableSortedSet<T> of numbers", static items => ImmutableSortedSet.CreateRange(items), 3, 1, 2);
        yield return Sequence("ImmutableSortedSet<T> of strings", static items => ImmutableSortedSet.CreateRange(items), "b", "a");
        yield return Sequence("ArraySegment<T> of numbers", static items => new ArraySegment<int>([0, .. items, 9], 1, items.Count()), 3, 1, 2);
        yield return Sequence("ArraySegment<T> with no element", static items => new ArraySegment<int>([.. items]), Array.Empty<int>());
        yield return Sequence("ImmutableArray<T> of arrays", static items => ImmutableArray.CreateRange(items), [1, 2], Array.Empty<int>());
    }

    /// <summary>
    /// Creates the rows of the types that hold values of their own type, directly and through another.
    /// </summary>
    /// <returns>The rows.</returns>
    private static IEnumerable<object[]> SelfReferencing()
    {
        yield return Sequence("a list of its own type", static items => new NestedList(items), [], new NestedList([[]]));
        yield return Map("a dictionary of its own type", static entries => new NestedMap(entries), KeyValuePair.Create("a", new NestedMap()), KeyValuePair.Create("b", new NestedMap([KeyValuePair.Create("c", new NestedMap())])));
        yield return Sequence("a list of dictionaries of its own type", static items => new AlternatingList(items), new AlternatingMap(), new AlternatingMap([KeyValuePair.Create("a", new AlternatingList([new()]))]));
        yield return Map("a dictionary of lists of its own type", static entries => new AlternatingMap(entries), KeyValuePair.Create("a", new AlternatingList()), KeyValuePair.Create("b", new AlternatingList([new()])));
    }

    /// <summary>
    /// Creates the rows of the collections of pairs, which are not dictionaries.
    /// </summary>
    /// <returns>The rows.</returns>
    private static IEnumerable<object[]> PairCollections()
    {
        yield return Sequence("a list of pairs", static items => new List<KeyValuePair<string, int>>(items), KeyValuePair.Create("b", 1), KeyValuePair.Create("a", 2));
        yield return Sequence("a list of pairs that hold pairs", static items => new List<KeyValuePair<string, KeyValuePair<int, string>>>(items), KeyValuePair.Create("a", KeyValuePair.Create(1, "x")));
        yield return Sequence("ImmutableArray<T> of pairs", static items => ImmutableArray.CreateRange(items), KeyValuePair.Create("b", 1), KeyValuePair.Create("a", 2));
    }

    /// <summary>
    /// Creates the rows of the dictionary types for one type of key and of value.
    /// </summary>
    /// <typeparam name="TKey">The type of the keys.</typeparam>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="kind">What the dictionaries hold.</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The rows.</returns>
    private static IEnumerable<object[]> DictionariesOf<TKey, TValue>(string kind, params KeyValuePair<TKey, TValue>[] entries)
        where TKey : notnull
    {
        yield return Map($"ImmutableDictionary<TKey, TValue> {kind}", static entries => ImmutableDictionary.CreateRange(entries), entries);
        yield return Map($"IImmutableDictionary<TKey, TValue> {kind}", static entries => (IImmutableDictionary<TKey, TValue>)ImmutableDictionary.CreateRange(entries), entries);
        yield return Map($"ImmutableSortedDictionary<TKey, TValue> {kind}", static entries => ImmutableSortedDictionary.CreateRange(entries), entries);
        yield return Map($"FrozenDictionary<TKey, TValue> {kind}", static entries => entries.ToFrozenDictionary(), entries);
        yield return Map($"ReadOnlyDictionary<TKey, TValue> {kind}", static entries => new ReadOnlyDictionary<TKey, TValue>(new Dictionary<TKey, TValue>(entries)), entries);
    }

    /// <summary>
    /// Creates the row of a sequence, which is written like an array of its elements.
    /// </summary>
    /// <typeparam name="TCollection">The collection type.</typeparam>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <param name="name">The name of the row.</param>
    /// <param name="create">Creates the collection from its elements.</param>
    /// <param name="items">The elements.</param>
    /// <returns>The row.</returns>
    private static object[] Sequence<TCollection, T>(string name, Func<IEnumerable<T>, TCollection> create, params T[] items)
        where TCollection : IEnumerable<T> =>
        [new CollectionTypeKat<TCollection, T[], T>(name, create, static items => [.. items], items)];

    /// <summary>
    /// Creates the row of a dictionary, which is written like a <see cref="Dictionary{TKey, TValue}" /> of its entries.
    /// </summary>
    /// <typeparam name="TDictionary">The dictionary type.</typeparam>
    /// <typeparam name="TKey">The type of the keys.</typeparam>
    /// <typeparam name="TValue">The type of the values.</typeparam>
    /// <param name="name">The name of the row.</param>
    /// <param name="create">Creates the dictionary from its entries.</param>
    /// <param name="entries">The entries.</param>
    /// <returns>The row.</returns>
    private static object[] Map<TDictionary, TKey, TValue>(string name, Func<IEnumerable<KeyValuePair<TKey, TValue>>, TDictionary> create, params KeyValuePair<TKey, TValue>[] entries)
        where TDictionary : IEnumerable<KeyValuePair<TKey, TValue>>
        where TKey : notnull =>
        [new CollectionTypeKat<TDictionary, Dictionary<TKey, TValue>, KeyValuePair<TKey, TValue>>(name, create, static entries => new Dictionary<TKey, TValue>(entries), entries)];
}
