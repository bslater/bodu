// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTableWriterNode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Represents a table buffered in the <see cref="Utf8TomlWriter" /> value tree, holding its key/value pairs in the
/// order they were written.
/// </summary>
/// <remarks>
/// Insertion order is preserved so that canonical output reproduces document order: inline scalars and arrays are
/// emitted first, then sub-tables under <c>[header]</c> sections and arrays of tables under <c>[[header]]</c> sections,
/// each in the order its key first appeared. A sub-table written as an inline one is emitted among the first.
/// </remarks>
internal sealed class TomlTableWriterNode
    : TomlWriterNode
{
    /// <summary>The number of keys at which a table starts to keep a hashed key set instead of scanning its pairs.</summary>
    private const int KeySetThreshold = 16;

    /// <summary>The key/value pairs of the table, in insertion order.</summary>
    private readonly List<KeyValuePair<string, TomlWriterNode>> _items = [];

    /// <summary>The set of keys already present, used to reject duplicates once the table reaches <see cref="KeySetThreshold" /> keys; until then <see langword="null" />, and the pairs are scanned instead.</summary>
    private HashSet<string>? _keys;

    /// <summary>
    /// Gets the key/value pairs of the table, in insertion order.
    /// </summary>
    /// <value>
    /// The ordered key/value pairs, as the list itself, so that the canonical writer's enumeration of them uses the
    /// list's struct enumerator rather than boxing one per table.
    /// </value>
    internal List<KeyValuePair<string, TomlWriterNode>> Items => _items;

    /// <summary>
    /// Gets or sets a value indicating whether the table is rendered inline when it is a table member or an array
    /// element.
    /// </summary>
    /// <value><see langword="true" /> when it is; otherwise, <see langword="false" />.</value>
    internal bool IsInline { get; set; }

    /// <summary>
    /// Indicates whether the table already contains <paramref name="key" />.
    /// </summary>
    /// <param name="key">The key to test.</param>
    /// <returns><see langword="true" /> when the key is present; otherwise <see langword="false" />.</returns>
    internal bool ContainsKey(string key)
    {
        if (_keys is not null)
            return _keys.Contains(key);

        foreach (KeyValuePair<string, TomlWriterNode> item in _items)
        {
            if (string.Equals(item.Key, key, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Adds a key/value pair to the table.
    /// </summary>
    /// <param name="key">The property key.</param>
    /// <param name="value">The buffered value node.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="key" /> has already been written to the table; duplicate keys would make the emitted
    /// document invalid TOML.
    /// </exception>
    internal void Add(string key, TomlWriterNode value)
    {
        if (_keys is not null ? !_keys.Add(key) : ContainsKey(key))
            throw new InvalidOperationException(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_WriterDuplicateKey, key));

        _items.Add(new KeyValuePair<string, TomlWriterNode>(key, value));

        // A small table's pairs are scanned, which costs less than hashing and allocates nothing; a table that reaches
        // the threshold builds the set once so that each later key is checked in constant time.
        if (_keys is null && _items.Count == KeySetThreshold)
        {
            _keys = new HashSet<string>(KeySetThreshold * 2, StringComparer.Ordinal);
            foreach (KeyValuePair<string, TomlWriterNode> item in _items)
                _keys.Add(item.Key);
        }
    }
}
