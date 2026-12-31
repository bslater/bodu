// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ReadOnlyMap.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Test.Serialization;

/// <summary>
/// A dictionary that cannot be created without its entries.
/// </summary>
public sealed class ReadOnlyMap
    : IReadOnlyDictionary<string, int>
{
    /// <summary>The entries.</summary>
    private readonly Dictionary<string, int> _entries;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyMap" /> class.
    /// </summary>
    /// <param name="entries">The entries.</param>
    public ReadOnlyMap(IEnumerable<KeyValuePair<string, int>> entries)
    {
        _entries = new Dictionary<string, int>(entries);
    }

    /// <inheritdoc />
    public IEnumerable<string> Keys =>
        _entries.Keys;

    /// <inheritdoc />
    public IEnumerable<int> Values =>
        _entries.Values;

    /// <inheritdoc />
    public int Count =>
        _entries.Count;

    /// <inheritdoc />
    public int this[string key] =>
        _entries[key];

    /// <inheritdoc />
    public bool ContainsKey(string key) =>
        _entries.ContainsKey(key);

    /// <inheritdoc />
    public bool TryGetValue(string key, out int value) =>
        _entries.TryGetValue(key, out value);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, int>> GetEnumerator() =>
        _entries.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
