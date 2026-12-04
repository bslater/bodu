// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EntryEnumerator{T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

#if BENCODE
namespace Bodu.Text.Bencode.Serialization.Converters;
#elif TOML
namespace Bodu.Text.Toml.Serialization.Converters;
#elif YAML
namespace Bodu.Text.Yaml.Serialization.Converters;
#endif

/// <summary>
/// Enumerates the entries of a dictionary being written, walking a <see cref="Dictionary{TKey, TValue}" /> through its
/// own enumerator and any other dictionary through its <see cref="IEnumerable{T}" /> enumerator.
/// </summary>
/// <typeparam name="TKey">The key type.</typeparam>
/// <typeparam name="TValue">The value type.</typeparam>
/// <remarks>
/// <para>
/// A <see langword="foreach" /> over a dictionary typed as <see cref="IEnumerable{T}" /> boxes its enumerator and calls
/// it through the interface for every entry. This enumerator walks a dictionary of exactly
/// <see cref="Dictionary{TKey, TValue}" /> through the dictionary's own enumerator, which yields the same entries in
/// the same order and fails the same way when the dictionary changes; a derived dictionary, which could reimplement its
/// enumeration, and every other dictionary are enumerated through the interface, as before.
/// </para>
/// <para>
/// The enumerator is a mutable struct that a <see langword="foreach" /> statement consumes once, through its
/// <see cref="GetEnumerator" />; it is not meant to be copied.
/// </para>
/// </remarks>
internal struct EntryEnumerator<TKey, TValue>
    : IDisposable
    where TKey : notnull
{
    /// <summary>The enumerator of any dictionary other than a <see cref="Dictionary{TKey, TValue}" />, or <see langword="null" />.</summary>
    private readonly IEnumerator<KeyValuePair<TKey, TValue>>? _enumerator;

    /// <summary>The dictionary's own enumerator, meaningful only when <see cref="_enumerator" /> is <see langword="null" />.</summary>
    private Dictionary<TKey, TValue>.Enumerator _dictionary;

    /// <summary>
    /// Initializes a new instance of the <see cref="EntryEnumerator{TKey, TValue}" /> struct.
    /// </summary>
    /// <param name="source">The dictionary being written.</param>
    internal EntryEnumerator(IEnumerable<KeyValuePair<TKey, TValue>> source)
    {
        _dictionary = default;
        _enumerator = null;

        if (source.GetType() == typeof(Dictionary<TKey, TValue>))
            _dictionary = ((Dictionary<TKey, TValue>)source).GetEnumerator();
        else
            _enumerator = source.GetEnumerator();
    }

    /// <summary>
    /// Creates an enumerator of a dictionary given as an object, testing whether it is a dictionary of exactly
    /// <see cref="Dictionary{TKey, TValue}" /> before casting it to <see cref="IEnumerable{T}" />.
    /// </summary>
    /// <param name="source">The dictionary, which implements <see cref="IEnumerable{T}" /> of its entries.</param>
    /// <returns>The enumerator the constructor creates for <paramref name="source" />.</returns>
    /// <exception cref="InvalidCastException">
    /// Thrown when <paramref name="source" /> does not implement <see cref="IEnumerable{T}" /> of its entries.
    /// </exception>
    /// <remarks>
    /// The constructor tests the same type after the cast, which a dictionary of exactly
    /// <see cref="Dictionary{TKey, TValue}" /> always passes, so only the casts, which a generic type in shared code
    /// checks through the runtime's cast cache, are saved for it; any other dictionary is cast as before.
    /// </remarks>
    internal static EntryEnumerator<TKey, TValue> Create(object source)
    {
        if (source.GetType() != typeof(Dictionary<TKey, TValue>))
            return new EntryEnumerator<TKey, TValue>((IEnumerable<KeyValuePair<TKey, TValue>>)source);

        EntryEnumerator<TKey, TValue> entries = default;
        entries._dictionary = Unsafe.As<Dictionary<TKey, TValue>>(source).GetEnumerator();
        return entries;
    }

    /// <summary>
    /// Gets the current entry.
    /// </summary>
    /// <value>The entry at the enumerator's position.</value>
    public KeyValuePair<TKey, TValue> Current =>
        _enumerator is null ? _dictionary.Current : _enumerator.Current;

    /// <summary>
    /// Returns the enumerator itself, so a <see langword="foreach" /> statement can consume it.
    /// </summary>
    /// <returns>This enumerator.</returns>
    public readonly EntryEnumerator<TKey, TValue> GetEnumerator() =>
        this;

    /// <summary>
    /// Advances to the next entry.
    /// </summary>
    /// <returns><see langword="true" /> when an entry follows; otherwise <see langword="false" />.</returns>
    public bool MoveNext() =>
        _enumerator is null ? _dictionary.MoveNext() : _enumerator.MoveNext();

    /// <summary>
    /// Releases the interface enumerator of a dictionary other than a <see cref="Dictionary{TKey, TValue}" />.
    /// </summary>
    public readonly void Dispose() =>
        _enumerator?.Dispose();
}
