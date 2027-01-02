// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlObject.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Nodes;

/// <summary>
/// Represents a mutable YAML mapping node whose entries preserve insertion order.
/// </summary>
/// <remarks>
/// <para>
/// A node may appear at most once in a tree. Adding or assigning a value that already belongs to a container, this
/// mapping included, throws an <see cref="InvalidOperationException" />; removing an entry or replacing its value
/// detaches the value so that it can be added elsewhere. Adding the mapping to itself or to one of its own descendants
/// throws an <see cref="InvalidOperationException" /> as well.
/// </para>
/// <para>
/// A mapping may be read from several threads at once as long as none of them changes it.
/// </para>
/// </remarks>
public sealed class YamlObject
    : YamlNode,
    IEnumerable<KeyValuePair<string, YamlNode?>>
{
    /// <summary>The most entries a parsed mapping keeps in <see cref="_parsed" />; a longer one is entered in <see cref="_order" /> and <see cref="_entries" /> as it is parsed, since building them afterwards costs more.</summary>
    private const int MaxParsedCount = 8;

    /// <summary>The number of keys looked for in <see cref="_parsed" /> one entry after another before <see cref="_entries" /> is built to find the next.</summary>
    private const int MaxSearches = 8;

    /// <summary>The mapping keys in insertion order, or <see langword="null" /> while only <see cref="_parsed" /> holds them.</summary>
    private List<string>? _order;

    /// <summary>The key-to-node map, compared ordinally, or <see langword="null" /> while only <see cref="_parsed" /> holds the entries.</summary>
    private Dictionary<string, YamlNode?>? _entries;

    /// <summary>The array that begins with the entries of a short parsed mapping in order, or <see langword="null" /> when the mapping was not parsed, is longer, or has been changed.</summary>
    /// <remarks>
    /// Most mappings of a document are short, and are read a few keys at a time or only written out again, so the list
    /// and the map, which are most of what a short mapping costs, are built from the entries when they are first
    /// needed. Readers on several threads may build either at once; the first to publish it provides it for all. The
    /// entries stay until the mapping is changed, so that no reader finds them gone.
    /// </remarks>
    private KeyValuePair<string, YamlNode?>[]? _parsed;

    /// <summary>The number of entries <see cref="_parsed" /> begins with.</summary>
    private int _parsedCount;

    /// <summary>The number of keys looked for in <see cref="_parsed" /> so far, which readers on several threads may count short.</summary>
    private int _searches;

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlObject" /> class with no entries.
    /// </summary>
    public YamlObject()
    {
        _order = [];
        _entries = new Dictionary<string, YamlNode?>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlObject" /> class with no entries and room for a known number of
    /// them, which <see cref="AddParsed" /> adds as a parsed mapping is built.
    /// </summary>
    /// <param name="capacity">The number of entries the mapping will hold.</param>
    internal YamlObject(int capacity)
    {
        if (capacity <= MaxParsedCount)
        {
            _parsed = capacity == 0 ? [] : new KeyValuePair<string, YamlNode?>[capacity];
            return;
        }

        _order = new List<string>(capacity);
        _entries = new Dictionary<string, YamlNode?>(capacity, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gets the number of entries in the mapping.
    /// </summary>
    /// <value>The entry count.</value>
    public int Count => _parsed is null ? _order!.Count : _parsedCount;

    /// <summary>
    /// Gets the keys of the mapping in insertion order.
    /// </summary>
    /// <value>The ordered keys.</value>
    public IReadOnlyList<string> Keys => _order ?? CreateOrder();

    /// <summary>
    /// Gets or sets the node mapped to the specified key, adding it when absent.
    /// </summary>
    /// <param name="key">The mapping key.</param>
    /// <value>The mapped node, or <see langword="null" />.</value>
    /// <exception cref="ArgumentNullException"><paramref name="key" /> is <see langword="null" />.</exception>
    /// <exception cref="InvalidOperationException">
    /// The assigned node already belongs to a container, and is not the value mapped to <paramref name="key" />; or the
    /// assigned node is this mapping or one of its ancestors.
    /// </exception>
    /// <remarks>
    /// Assigning over an entry detaches the replaced node, so that it can be added elsewhere. Assigning an entry's
    /// value over itself leaves the mapping unchanged.
    /// </remarks>
    public override YamlNode? this[string key]
    {
        get
        {
            Bodu.ThrowHelper.ThrowIfNull(key);
            return TryGetValue(key, out YamlNode? node) ? node : null;
        }

        set
        {
            Bodu.ThrowHelper.ThrowIfNull(key);

            bool exists = TryGetValue(key, out YamlNode? existing);
            if (exists && ReferenceEquals(existing, value))
                return;

            value?.ThrowIfCannotJoin(this);

            PrepareToChange();
            if (!exists)
                _order.Add(key);

            _entries[key] = value;
            value?.Parent = this;
            existing?.Parent = null;
        }
    }

    /// <summary>
    /// Adds an entry to the mapping.
    /// </summary>
    /// <param name="key">The entry key.</param>
    /// <param name="value">The entry value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException">An entry with the same key already exists.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="value" /> already belongs to a container, or is this mapping or one of its ancestors.
    /// </exception>
    public void Add(string key, YamlNode? value)
    {
        Bodu.ThrowHelper.ThrowIfNull(key);
        if (ContainsKey(key))
            throw new ArgumentException(YamlResourceStrings.Arg_Invalid_YamlDuplicateKey, nameof(key));

        value?.ThrowIfCannotJoin(this);

        PrepareToChange();
        _order.Add(key);
        _entries[key] = value;
        value?.Parent = this;
    }

    /// <summary>
    /// Adds an entry read from a parsed mapping, whose keys the parser has already made unique, to a mapping created
    /// for them that has not been used yet.
    /// </summary>
    /// <param name="key">The entry key, which the mapping does not hold.</param>
    /// <param name="value">The entry value, a node that belongs to no container yet.</param>
    internal void AddParsed(string key, YamlNode? value)
    {
        if (_parsed is null)
        {
            _entries!.Add(key, value);
            _order!.Add(key);
        }
        else
        {
            if (_parsedCount == _parsed.Length)
                Array.Resize(ref _parsed, Math.Max(MaxParsedCount, _parsedCount * 2));

            _parsed[_parsedCount++] = new KeyValuePair<string, YamlNode?>(key, value);
        }

        value?.Parent = this;
    }

    /// <summary>
    /// Determines whether the mapping contains the specified key.
    /// </summary>
    /// <param name="key">The key to locate.</param>
    /// <returns><see langword="true" /> when the key is present.</returns>
    public bool ContainsKey(string key) => TryGetValue(key, out _);

    /// <summary>
    /// Removes the entry with the specified key, detaching its value.
    /// </summary>
    /// <param name="key">The key to remove.</param>
    /// <returns><see langword="true" /> when an entry was removed.</returns>
    public bool Remove(string key)
    {
        PrepareToChange();
        if (!_entries.Remove(key, out YamlNode? removed))
            return false;

        _order.Remove(key);
        removed?.Parent = null;
        return true;
    }

    /// <summary>
    /// Attempts to get the node mapped to the specified key.
    /// </summary>
    /// <param name="key">The key to locate.</param>
    /// <param name="value">When the method returns <see langword="true" />, the mapped node.</param>
    /// <returns><see langword="true" /> when the key is present.</returns>
    public bool TryGetValue(string key, out YamlNode? value) =>
        _entries is { } entries ? entries.TryGetValue(key, out value) : TryGetParsedValue(key, out value);

    /// <summary>
    /// Returns an enumerator over the entries in insertion order.
    /// </summary>
    /// <returns>The entry enumerator.</returns>
    public IEnumerator<KeyValuePair<string, YamlNode?>> GetEnumerator()
    {
        int position = 0;
        foreach (string key in _order ?? CreateOrder())
        {
            // The entries are read at each step, as a value replaced while the mapping is enumerated leaves only the
            // map holding them.
            YamlNode? value = _parsed is { } parsed ? parsed[position].Value : _entries![key];
            position++;
            yield return new KeyValuePair<string, YamlNode?>(key, value);
        }
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public override void WriteTo(Utf8YamlWriter writer)
    {
        writer.WriteStartMapping();
        if (_parsed is not null)
        {
            foreach (ref readonly KeyValuePair<string, YamlNode?> entry in _parsed.AsSpan(0, _parsedCount))
            {
                writer.WritePropertyName(entry.Key);
                WriteChild(writer, entry.Value);
            }
        }
        else
        {
            foreach (string key in _order!)
            {
                writer.WritePropertyName(key);
                WriteChild(writer, _entries![key]);
            }
        }

        writer.WriteEndMapping();
    }

    /// <summary>
    /// Attempts to get the node mapped to the specified key from the entries of a short parsed mapping, or through the
    /// map built from them once they have been searched often enough for it to pay.
    /// </summary>
    /// <param name="key">The key to locate.</param>
    /// <param name="value">When the method returns <see langword="true" />, the mapped node.</param>
    /// <returns><see langword="true" /> when the key is present.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key" /> is <see langword="null" />.</exception>
    private bool TryGetParsedValue(string key, out YamlNode? value)
    {
        Bodu.ThrowHelper.ThrowIfNull(key);

        if (_searches >= MaxSearches)
            return CreateEntries().TryGetValue(key, out value);

        _searches++;
        foreach (ref readonly KeyValuePair<string, YamlNode?> entry in _parsed.AsSpan(0, _parsedCount))
        {
            if (entry.Key == key)
            {
                value = entry.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>
    /// Builds the list of a short parsed mapping's keys and publishes it, unless another reader has done so already.
    /// </summary>
    /// <returns>The published list.</returns>
    private List<string> CreateOrder()
    {
        var order = new List<string>(_parsedCount);
        foreach (ref readonly KeyValuePair<string, YamlNode?> entry in _parsed.AsSpan(0, _parsedCount))
            order.Add(entry.Key);

        return Interlocked.CompareExchange(ref _order, order, null) ?? order;
    }

    /// <summary>
    /// Builds the key-to-node map of a short parsed mapping and publishes it, unless another reader has done so
    /// already.
    /// </summary>
    /// <returns>The published map.</returns>
    private Dictionary<string, YamlNode?> CreateEntries()
    {
        var entries = new Dictionary<string, YamlNode?>(_parsedCount, StringComparer.Ordinal);
        foreach (ref readonly KeyValuePair<string, YamlNode?> entry in _parsed.AsSpan(0, _parsedCount))
            entries.Add(entry.Key, entry.Value);

        return Interlocked.CompareExchange(ref _entries, entries, null) ?? entries;
    }

    /// <summary>
    /// Makes the list of keys and the key-to-node map what holds the entries, as a change to the mapping needs.
    /// </summary>
    [MemberNotNull(nameof(_order), nameof(_entries))]
    private void PrepareToChange()
    {
        _order ??= CreateOrder();
        _entries ??= CreateEntries();
        _parsed = null;
    }
}
