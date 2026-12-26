// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ReadOnlyBag.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Test.Serialization;

/// <summary>
/// A collection with members, none of which can be set, so only its elements describe it.
/// </summary>
public sealed class ReadOnlyBag
    : IReadOnlyCollection<int>
{
    /// <summary>The elements.</summary>
    private readonly int[] _items;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyBag" /> class.
    /// </summary>
    /// <param name="items">The elements.</param>
    public ReadOnlyBag(IEnumerable<int> items)
    {
        _items = [.. items];
    }

    /// <inheritdoc />
    public int Count =>
        _items.Length;

    /// <summary>
    /// Gets the largest element.
    /// </summary>
    /// <value>The largest element, or zero when there is none.</value>
    public int Largest =>
        _items.Length == 0 ? 0 : _items.Max();

    /// <inheritdoc />
    public IEnumerator<int> GetEnumerator() =>
        ((IEnumerable<int>)_items).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
