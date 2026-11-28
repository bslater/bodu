// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EntryEnumerator{T,T}.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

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
