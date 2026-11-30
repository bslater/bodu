// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ElementEnumerator{T}.cs" company="Bodu Pty. Ltd.">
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
/// Enumerates the elements of a collection being written, walking an array or a <see cref="List{T}" /> directly and any
/// other collection through its <see cref="IEnumerable{T}" /> enumerator.
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
/// <remarks>
/// <para>
/// A <see langword="foreach" /> over a collection typed as <see cref="IEnumerable{T}" /> allocates the enumerator of an
/// array or a list and calls it through the interface for every element. This enumerator walks an array of exactly
/// <c>T[]</c> by index and a list of exactly <see cref="List{T}" /> through the list's own enumerator, which yield the
/// same elements in the same order and fail the same way when the list changes; a derived list, which could reimplement
/// its enumeration, and every other collection are enumerated through the interface, as before.
/// </para>
/// <para>
/// The enumerator is a mutable struct that a <see langword="foreach" /> statement consumes once, through its
/// <see cref="GetEnumerator" />; it is not meant to be copied.
/// </para>
/// </remarks>
internal struct ElementEnumerator<T>
    : IDisposable
{
    /// <summary>The array walked by index, or <see langword="null" />.</summary>
    private readonly T[]? _array;

    /// <summary>The enumerator of any collection other than an array or a list, or <see langword="null" />.</summary>
    private readonly IEnumerator<T>? _enumerator;

    /// <summary>Whether the collection is a list walked through <see cref="_list" />.</summary>
    private readonly bool _isList;

    /// <summary>The list's own enumerator, meaningful only when <see cref="_isList" /> is <see langword="true" />.</summary>
    private List<T>.Enumerator _list;

    /// <summary>The index of the current array element.</summary>
    private int _index;

    /// <summary>
    /// Initializes a new instance of the <see cref="ElementEnumerator{T}" /> struct.
    /// </summary>
    /// <param name="source">The collection being written.</param>
    internal ElementEnumerator(IEnumerable<T> source)
    {
        _array = null;
        _enumerator = null;
        _isList = false;
        _list = default;
        _index = -1;

        if (source.GetType() == typeof(T[]))
        {
            _array = (T[])source;
        }
        else if (source.GetType() == typeof(List<T>))
        {
            _list = ((List<T>)source).GetEnumerator();
            _isList = true;
        }
        else
        {
            _enumerator = source.GetEnumerator();
        }
    }

    /// <summary>
    /// Creates an enumerator of a collection given as an object, testing whether it is an array or a list of exactly
    /// <typeparamref name="T" /> before casting it to <see cref="IEnumerable{T}" />.
    /// </summary>
    /// <param name="source">The collection, which implements <see cref="IEnumerable{T}" />.</param>
    /// <returns>The enumerator the constructor creates for <paramref name="source" />.</returns>
    /// <exception cref="InvalidCastException">
    /// Thrown when <paramref name="source" /> does not implement <see cref="IEnumerable{T}" />.
    /// </exception>
    /// <remarks>
    /// The constructor tests the same types after the cast, which an array or list of exactly <typeparamref name="T" />
    /// always passes, so for them only the casts are saved, which a generic type in shared code checks through the
    /// runtime's cast cache; any other collection is cast as before.
    /// </remarks>
    internal static ElementEnumerator<T> Create(object source)
    {
        Type type = source.GetType();
        if (type == typeof(T[]))
            return new ElementEnumerator<T>(Unsafe.As<T[]>(source));

        if (type == typeof(List<T>))
            return new ElementEnumerator<T>(Unsafe.As<List<T>>(source));

        return new ElementEnumerator<T>((IEnumerable<T>)source);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ElementEnumerator{T}" /> struct over an array of exactly
    /// <typeparamref name="T" />, walked by index.
    /// </summary>
    /// <param name="array">The array.</param>
    private ElementEnumerator(T[] array)
    {
        _array = array;
        _enumerator = null;
        _isList = false;
        _list = default;
        _index = -1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ElementEnumerator{T}" /> struct over a list of exactly
    /// <see cref="List{T}" />, walked through the list's own enumerator.
    /// </summary>
    /// <param name="list">The list.</param>
    private ElementEnumerator(List<T> list)
    {
        _array = null;
        _enumerator = null;
        _isList = true;
        _list = list.GetEnumerator();
        _index = -1;
    }

    /// <summary>
    /// Gets the current element.
    /// </summary>
    /// <value>The element at the enumerator's position.</value>
    public T Current =>
        _array is not null ? _array[_index] : _isList ? _list.Current : _enumerator!.Current;

    /// <summary>
    /// Returns the enumerator itself, so a <see langword="foreach" /> statement can consume it.
    /// </summary>
    /// <returns>This enumerator.</returns>
    public readonly ElementEnumerator<T> GetEnumerator() =>
        this;

    /// <summary>
    /// Advances to the next element.
    /// </summary>
    /// <returns><see langword="true" /> when an element follows; otherwise <see langword="false" />.</returns>
    public bool MoveNext()
    {
        if (_array is not null)
            return ++_index < _array.Length;

        return _isList ? _list.MoveNext() : _enumerator!.MoveNext();
    }

    /// <summary>
    /// Releases the interface enumerator of a collection other than an array or a list.
    /// </summary>
    public readonly void Dispose() =>
        _enumerator?.Dispose();
}
