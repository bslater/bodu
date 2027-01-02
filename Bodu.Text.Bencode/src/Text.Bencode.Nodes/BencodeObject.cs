// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeObject.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;
using System.Text;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode.Nodes;

/// <summary>
/// Represents a mutable Bencode (BEP 3) dictionary as a string-keyed collection of child nodes.
/// </summary>
/// <remarks>
/// Keys are CLR strings encoded as UTF-8 byte strings on the wire, so
/// <see cref="BencodeNode.Parse(ReadOnlySpan{byte})" /> refuses a dictionary key that is not valid UTF-8 text with
/// <see cref="BencodeFormatException" /> rather than alter it; read a document with binary keys, such as the info-hash
/// keys of a tracker's scrape response, through <see cref="Document.BencodeDocument" /> or
/// <see cref="Reader.Utf8BencodeReader" />. In-memory ordering is not contractual: the writer emits entries in
/// canonical ascending bytewise key order regardless of insertion order. A value may be <see langword="null" /> in
/// memory, but an object containing a <see langword="null" /> value cannot be written because Bencode has no null
/// token. Adding a node that already belongs to a container, this one included, or adding the object to itself or to
/// one of its own descendants, throws an <see cref="InvalidOperationException" />; removing or replacing a value
/// detaches it, clearing its <see cref="BencodeNode.Parent" /> so it can be added to another container. An object may
/// be read from several threads at once as long as none of them changes it.
/// <example>
/// <code language="csharp">
///<![CDATA[
/// var dictionary = new BencodeObject
/// {
///     ["announce"] = BencodeValue.Create("http://tracker.example/announce"),
///     ["info"] = new BencodeObject { ["name"] = BencodeValue.Create("data.bin") },
/// };
///
/// // Keys are emitted in canonical (ascending bytewise) order regardless of add order.
/// byte[] encoded = dictionary.ToByteArray();
///]]>
/// </code>
/// </example>
/// </remarks>
public sealed class BencodeObject
    : BencodeNode, IDictionary<string, BencodeNode?>
{
    /// <summary>The number of properties a parsed object of unknown size first has room for.</summary>
    private const int MinimumCapacity = 4;

    /// <summary>The most properties of a parsed object among which a name is looked for one after another; those of a larger one are found through <see cref="_properties" />.</summary>
    private const int MaxSearchedCount = 8;

    /// <summary>The number of names looked for in <see cref="_parsed" /> one property after another before <see cref="_properties" /> is built to find the next.</summary>
    private const int MaxSearches = 8;

    /// <summary>The map of property names to child nodes, or <see langword="null" /> while only <see cref="_parsed" /> holds them.</summary>
    private Dictionary<string, BencodeNode?>? _properties;

    /// <summary>The array that begins with the properties of a parsed object, in the order they were read, or <see langword="null" /> when the object was not parsed or has been changed.</summary>
    /// <remarks>
    /// A parsed tree is often read a few properties at a time, or only written out again, so the map, which is most of
    /// what a small object costs, is built from the properties when it is first needed. Readers on several threads may
    /// build it at once; the first to publish it provides it for all. The properties stay until the object is changed,
    /// so that no reader finds them gone.
    /// </remarks>
    private KeyValuePair<string, BencodeNode?>[]? _parsed;

    /// <summary>The number of properties <see cref="_parsed" /> begins with.</summary>
    private int _parsedCount;

    /// <summary>The number of names looked for in <see cref="_parsed" /> so far, which readers on several threads may count short.</summary>
    private int _searches;

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeObject" /> class that is empty.
    /// </summary>
    public BencodeObject()
    {
        _properties = new Dictionary<string, BencodeNode?>(StringComparer.Ordinal);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeObject" /> class that is empty, using the supplied options
    /// to select the property-name comparison.
    /// </summary>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <remarks>
    /// When <see cref="BencodeNodeOptions.PropertyNameCaseInsensitive" /> is <see langword="true" />, in-memory
    /// property-name lookups use <see cref="StringComparer.OrdinalIgnoreCase" />; otherwise they use
    /// <see cref="StringComparer.Ordinal" />. The option does not affect serialization.
    /// </remarks>
    public BencodeObject(BencodeNodeOptions options)
    {
        _properties = new Dictionary<string, BencodeNode?>(
            options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeObject" /> class that is empty, using the supplied
    /// property-name comparer.
    /// </summary>
    /// <param name="comparer">The property-name comparer.</param>
    private BencodeObject(IEqualityComparer<string> comparer)
    {
        _properties = new Dictionary<string, BencodeNode?>(comparer);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeObject" /> class that is empty, for the properties of a
    /// parsed dictionary, which <see cref="AddParsed" /> adds.
    /// </summary>
    /// <param name="capacity">The number of properties the object is expected to hold, or zero when not known.</param>
    internal BencodeObject(int capacity)
    {
        _parsed = capacity == 0 ? [] : new KeyValuePair<string, BencodeNode?>[capacity];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeObject" /> class containing the supplied entries.
    /// </summary>
    /// <param name="items">The initial entries.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="items" /> is <see langword="null" />, or an entry's key is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when two entries share a key.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when a value already belongs to a container, or appears in <paramref name="items" /> more than once.
    /// </exception>
    /// <remarks>
    /// When an entry is rejected, construction fails and every value is left with the parent it had before, so the
    /// values can be added elsewhere.
    /// </remarks>
    public BencodeObject(IEnumerable<KeyValuePair<string, BencodeNode?>> items)
    {
        ThrowHelper.ThrowIfNull(items);

        _properties = new Dictionary<string, BencodeNode?>(StringComparer.Ordinal);
        try
        {
            foreach (KeyValuePair<string, BencodeNode?> item in items)
                Add(item.Key, item.Value);
        }
        catch
        {
            // The object is abandoned, so the values it already holds are released; the value that failed was never
            // attached.
            Clear();
            throw;
        }
    }

    /// <inheritdoc />
    public ICollection<string> Keys =>
        Properties.Keys;

    /// <inheritdoc />
    public ICollection<BencodeNode?> Values =>
        Properties.Values;

    /// <inheritdoc />
    public int Count =>
        _parsed is null ? _properties!.Count : _parsedCount;

    /// <inheritdoc />
    public bool IsReadOnly =>
        false;

    /// <summary>
    /// Gets or sets the value associated with the specified property name.
    /// </summary>
    /// <param name="key">The property name.</param>
    /// <value>The value associated with <paramref name="key" />, which may be <see langword="null" />.</value>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="key" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="KeyNotFoundException">
    /// Thrown by the getter when <paramref name="key" /> is not present.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the assigned node already belongs to a container, this object included, and is not the value mapped
    /// to <paramref name="key" />; or when the assigned node is this object or one of its ancestors.
    /// </exception>
    /// <remarks>
    /// Assigning over an existing entry detaches the replaced node, clearing its <see cref="BencodeNode.Parent" />.
    /// Assigning an entry's value over itself leaves the object unchanged.
    /// </remarks>
    public new BencodeNode? this[string key]
    {
        get => TryGetValue(key, out BencodeNode? value) ? value : Properties[key];
        set
        {
            ThrowHelper.ThrowIfNull(key);

            bool exists = TryGetValue(key, out BencodeNode? existing);
            if (exists && ReferenceEquals(existing, value))
                return;

            value?.AssignParent(this);
            existing?.Parent = null;

            PropertiesToChange()[key] = value;
        }
    }

    /// <inheritdoc />
    public override BencodeValueKind GetValueKind() =>
        BencodeValueKind.Object;

    /// <inheritdoc />
    /// <remarks>
    /// The value is attached only once the key has been accepted, so an add rejected because the key already exists
    /// leaves the value with the parent it had.
    /// </remarks>
    public void Add(string key, BencodeNode? value)
    {
        ThrowHelper.ThrowIfNull(key);

        // A value already held under this key falls through to the dictionary, which reports the duplicate key; a value
        // held anywhere else, under another key of this dictionary included, is rejected before anything changes.
        if (value is not null && !(ReferenceEquals(value.Parent, this) && ContainsKey(key)))
            value.ThrowIfCannotJoin(this);

        PropertiesToChange().Add(key, value);
        value?.AssignParent(this);
    }

    /// <inheritdoc />
    public void Add(KeyValuePair<string, BencodeNode?> item) =>
        Add(item.Key, item.Value);

    /// <inheritdoc />
    public void Clear()
    {
        Dictionary<string, BencodeNode?> properties = PropertiesToChange();
        foreach (BencodeNode? child in properties.Values)
        {
            child?.Parent = null;
        }

        properties.Clear();
    }

    /// <inheritdoc />
    public bool Contains(KeyValuePair<string, BencodeNode?> item) =>
        ((ICollection<KeyValuePair<string, BencodeNode?>>)Properties).Contains(item);

    /// <inheritdoc />
    public bool ContainsKey(string key) =>
        TryGetValue(key, out _);

    /// <inheritdoc />
    public void CopyTo(KeyValuePair<string, BencodeNode?>[] array, int arrayIndex) =>
        ((ICollection<KeyValuePair<string, BencodeNode?>>)Properties).CopyTo(array, arrayIndex);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, BencodeNode?>> GetEnumerator() =>
        Properties.GetEnumerator();

    /// <inheritdoc />
    public bool Remove(string key)
    {
        if (!PropertiesToChange().Remove(key, out BencodeNode? removed))
            return false;

        removed?.Parent = null;

        return true;
    }

    /// <inheritdoc />
    public bool Remove(KeyValuePair<string, BencodeNode?> item)
    {
        if (!((ICollection<KeyValuePair<string, BencodeNode?>>)PropertiesToChange()).Remove(item))
            return false;

        item.Value?.Parent = null;

        return true;
    }

    /// <inheritdoc />
    public bool TryGetValue(string key, out BencodeNode? value) =>
        _properties is { } properties ? properties.TryGetValue(key, out value) : TryGetParsedValue(key, out value);

    /// <summary>
    /// Attempts to get the value associated with the specified property name.
    /// </summary>
    /// <param name="propertyName">The property name to look up.</param>
    /// <param name="value">
    /// When this method returns <see langword="true" />, the value associated with <paramref name="propertyName" />;
    /// otherwise <see langword="null" />.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when a value is associated with <paramref name="propertyName" />; otherwise
    /// <see langword="false" />.
    /// </returns>
    public bool TryGetPropertyValue(string propertyName, out BencodeNode? value) =>
        TryGetValue(propertyName, out value);

    /// <inheritdoc />
    public override void WriteTo(Utf8BencodeWriter writer)
    {
        writer.WriteStartDictionary();
        if (_parsed is not null)
        {
            foreach (ref readonly KeyValuePair<string, BencodeNode?> entry in ParsedProperties)
                WriteProperty(writer, entry.Key, entry.Value);
        }
        else
        {
            foreach (KeyValuePair<string, BencodeNode?> entry in _properties!)
                WriteProperty(writer, entry.Key, entry.Value);
        }

        writer.WriteEndDictionary();
    }

    /// <inheritdoc />
    public override BencodeNode DeepClone()
    {
        if (_parsed is not null)
        {
            var parsedClone = new BencodeObject(_parsedCount);
            foreach (ref readonly KeyValuePair<string, BencodeNode?> entry in ParsedProperties)
                parsedClone.AddParsed(entry.Key, entry.Value?.DeepClone());

            return parsedClone;
        }

        // The clone must keep the source's property-name comparer so case-insensitive lookup semantics survive.
        var clone = new BencodeObject(_properties!.Comparer);
        foreach (KeyValuePair<string, BencodeNode?> entry in _properties)
            clone[entry.Key] = entry.Value?.DeepClone();

        return clone;
    }

    /// <inheritdoc />
    public override string ToString() =>
        Encoding.Latin1.GetString(ToByteArray());

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();

    /// <summary>
    /// Gets the properties of a parsed object that has not been changed, in the order they were read.
    /// </summary>
    /// <value>
    /// The properties, or an empty span when the object was not parsed, has been changed since, or is empty.
    /// </value>
    internal ReadOnlySpan<KeyValuePair<string, BencodeNode?>> ParsedProperties =>
        _parsed.AsSpan(0, _parsed is null ? 0 : _parsedCount);

    /// <summary>
    /// Gets the map of the properties, building it first when the object was parsed and has none.
    /// </summary>
    /// <value>The map every read that the parsed properties do not serve goes through.</value>
    private Dictionary<string, BencodeNode?> Properties =>
        _properties ?? CreateProperties();

    /// <summary>
    /// Adds a property read from a parsed dictionary to an object created for it that has not been used yet.
    /// </summary>
    /// <param name="key">The property name, which the object does not hold.</param>
    /// <param name="value">The property value, a node that belongs to no container yet.</param>
    internal void AddParsed(string key, BencodeNode? value)
    {
        if (_parsedCount == _parsed!.Length)
            Array.Resize(ref _parsed, Math.Max(MinimumCapacity, _parsedCount * 2));

        _parsed[_parsedCount++] = new KeyValuePair<string, BencodeNode?>(key, value);
        value?.Parent = this;
    }

    /// <summary>
    /// Writes one property.
    /// </summary>
    /// <param name="writer">The writer to emit into.</param>
    /// <param name="key">The property name.</param>
    /// <param name="value">The property value.</param>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when <paramref name="value" /> is <see langword="null" />, which Bencode cannot express.
    /// </exception>
    private static void WriteProperty(Utf8BencodeWriter writer, string key, BencodeNode? value)
    {
        if (value is null)
            throw new BencodeSerializationException(BencodeResourceStrings.Op_NotSupported_NullNode);

        writer.WritePropertyName(key);
        value.WriteTo(writer);
    }

    /// <summary>
    /// Attempts to get the value of a property from the properties of a parsed object, or through the map built from
    /// them when there are many or they have been searched often enough for it to pay.
    /// </summary>
    /// <param name="key">The property name to look up.</param>
    /// <param name="value">When this method returns <see langword="true" />, the property's value.</param>
    /// <returns><see langword="true" /> when the object holds the property.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="key" /> is <see langword="null" />.
    /// </exception>
    private bool TryGetParsedValue(string key, out BencodeNode? value)
    {
        ThrowHelper.ThrowIfNull(key);

        if (_parsedCount > MaxSearchedCount || _searches >= MaxSearches)
            return CreateProperties().TryGetValue(key, out value);

        _searches++;
        foreach (ref readonly KeyValuePair<string, BencodeNode?> property in ParsedProperties)
        {
            if (property.Key == key)
            {
                value = property.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>
    /// Builds the map of a parsed object's properties and publishes it, unless another reader has done so already.
    /// </summary>
    /// <returns>The published map.</returns>
    private Dictionary<string, BencodeNode?> CreateProperties()
    {
        var properties = new Dictionary<string, BencodeNode?>(_parsedCount, StringComparer.Ordinal);
        foreach (ref readonly KeyValuePair<string, BencodeNode?> property in ParsedProperties)
            properties.Add(property.Key, property.Value);

        return Interlocked.CompareExchange(ref _properties, properties, null) ?? properties;
    }

    /// <summary>
    /// Gets the map of the properties for a change, after which it alone holds them.
    /// </summary>
    /// <returns>The map, built first when the object was parsed and has none.</returns>
    private Dictionary<string, BencodeNode?> PropertiesToChange()
    {
        Dictionary<string, BencodeNode?> properties = Properties;
        _parsed = null;
        return properties;
    }
}
