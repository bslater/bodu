// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObject.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;
using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Represents a mutable TOML table as a string-keyed collection of child nodes.
/// </summary>
/// <remarks>
/// Entries are kept in insertion order - including across removals - which is also the order in which they are
/// serialized: the TOML writer emits a table's members in document order rather than re-sorting them. A value may be
/// <see langword="null" /> in memory, but a table containing a <see langword="null" /> value cannot be written because
/// TOML has no null token. Adding a node that already belongs to a container, this one included, or adding the object
/// to itself or to one of its own descendants, throws an <see cref="InvalidOperationException" />; removing or
/// replacing a value detaches it, clearing its <see cref="TomlNode.Parent" /> so it can be added to another container.
/// <example>
/// <code language="csharp">
///<![CDATA[
/// var table = new TomlObject
/// {
///     ["name"] = TomlValue.Create("orders"),
///     ["port"] = TomlValue.Create(8080),
/// };
/// table.Add("enabled", TomlValue.Create(true));
///
/// // The mutable tree serializes straight back to TOML text.
/// byte[] utf8 = table.ToUtf8Bytes();
///]]>
/// </code>
/// </example>
/// </remarks>
public sealed partial class TomlObject
    : TomlNode, IDictionary<string, TomlNode?>
{
    /// <summary>The property names in insertion order, kept consistent across removals so that enumeration and serialization order is deterministic.</summary>
    private readonly List<string> _order;

    /// <summary>The comparer used for property-name equality, shared by the map and the order list.</summary>
    private readonly StringComparer _comparer;

    /// <summary>The map of property names to the slots of <see cref="_values" /> that hold their values, which the first operation that looks a name up builds from <see cref="_order" />; <see langword="null" /> until then, which a table a parse has built and nothing has looked up still is.</summary>
    private Dictionary<string, int>? _slots;

    /// <summary>The members' values by slot. A slot is taken by an addition and never moves; a removal empties its slot, which <see cref="ReserveSlot" /> reclaims by compacting the slots.</summary>
    private TomlNode?[] _values;

    /// <summary>The number of slots of <see cref="_values" /> taken, emptied ones included; the next addition takes slot <see cref="_slotCount" />.</summary>
    private int _slotCount;

    /// <summary>The slot of the value of each name in <see cref="_order" />, by the name's position, once a removal has emptied a slot before the last; <see langword="null" /> while each name's slot is its position.</summary>
    private int[]? _orderSlots;

    /// <summary>The comments of the table; <see langword="null" /> until it is given or asked for any.</summary>
    private TomlComments? _comments;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlObject" /> class that is empty.
    /// </summary>
    public TomlObject()
        : this(StringComparer.Ordinal, 0)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlObject" /> class that is empty, using the supplied options to
    /// select the property-name comparison.
    /// </summary>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <remarks>
    /// When <see cref="TomlNodeOptions.PropertyNameCaseInsensitive" /> is <see langword="true" />, in-memory
    /// property-name lookups use <see cref="StringComparer.OrdinalIgnoreCase" />; otherwise they use
    /// <see cref="StringComparer.Ordinal" />. The option does not affect serialization.
    /// </remarks>
    public TomlObject(TomlNodeOptions options)
        : this(ComparerFor(options), 0)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlObject" /> class containing the supplied entries.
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
    public TomlObject(IEnumerable<KeyValuePair<string, TomlNode?>> items)
        : this(StringComparer.Ordinal, 0)
    {
        ThrowHelper.ThrowIfNull(items);

        try
        {
            foreach (KeyValuePair<string, TomlNode?> item in items)
                Add(item.Key, item.Value);
        }
        catch
        {
            // The table is abandoned, so the values it already holds are released; the value that failed was never
            // attached.
            Clear();
            throw;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlObject" /> class that is empty, with room for the supplied
    /// number of members, using the supplied options to select the property-name comparison.
    /// </summary>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <param name="capacity">
    /// The number of members the table is to hold, which a parse knows before it reads them.
    /// </param>
    /// <remarks>
    /// Reserving the members' room up front spares the map and the order list the growth they would otherwise go
    /// through; it changes nothing the table does.
    /// </remarks>
    internal TomlObject(TomlNodeOptions options, int capacity)
        : this(ComparerFor(options), capacity)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlObject" /> class that is empty, using the supplied
    /// property-name comparer and with room for the supplied number of members.
    /// </summary>
    /// <param name="comparer">The property-name comparer.</param>
    /// <param name="capacity">The number of members to reserve room for.</param>
    private TomlObject(StringComparer comparer, int capacity)
    {
        _comparer = comparer;
        _order = new List<string>(capacity);
        _values = capacity == 0 ? [] : new TomlNode?[capacity];
    }

    /// <inheritdoc />
    /// <remarks>
    /// The collection is a read-only view of the table's keys in insertion order, not a copy. Like
    /// <see cref="Dictionary{TKey, TValue}.Keys" />, a collection taken earlier lists the keys added to the table after
    /// it and no longer lists the keys removed, and an enumeration of it fails when the table changes.
    /// <see cref="Values" />, by contrast, is a snapshot.
    /// </remarks>
    public ICollection<string> Keys =>
        _order.AsReadOnly();

    /// <inheritdoc />
    /// <remarks>
    /// The collection is a read-only snapshot in insertion order, copied when the property is read, so later changes to
    /// the table do not appear in it.
    /// </remarks>
    public ICollection<TomlNode?> Values
    {
        get
        {
            var values = new List<TomlNode?>(_order.Count);
            for (int position = 0; position < _order.Count; position++)
                values.Add(_values[SlotAt(position)]);

            return values.AsReadOnly();
        }
    }

    /// <inheritdoc />
    public int Count =>
        _order.Count;

    /// <inheritdoc />
    public bool IsReadOnly =>
        false;

    /// <summary>
    /// Gets the comments at the end of the table, after its last member.
    /// </summary>
    /// <value>
    /// The comments in order, each the text after its <c>#</c>. The list is empty when there are none, and can be
    /// changed.
    /// </value>
    /// <remarks>
    /// The comments follow every member of the table, sub-tables included, so those of a root table end the document. A
    /// blank line separates them from a sub-table's section, which would otherwise seem to hold them. The text is
    /// written as that of <see cref="TomlNode.LeadingComments" /> is.
    /// </remarks>
    public IList<string> TrailingComments =>
        EnsureComments().EnsureTrailing();

    /// <inheritdoc />
    private protected override TomlComments? Comments =>
        _comments;

    /// <summary>
    /// Gets the map of property names to the slots of their values, building it the first time it is needed.
    /// </summary>
    /// <value>The map, which holds every member's name.</value>
    private Dictionary<string, int> Slots =>
        _slots ?? CreateSlots();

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
    /// Assigning over an existing entry detaches the replaced node, clearing its <see cref="TomlNode.Parent" />.
    /// Assigning an entry's value over itself leaves the object unchanged.
    /// </remarks>
    public new TomlNode? this[string key]
    {
        get => _values[Slots[key]];
        set
        {
            ThrowHelper.ThrowIfNull(key);

            bool exists = Slots.TryGetValue(key, out int slot);
            TomlNode? existing = exists ? _values[slot] : null;
            if (exists && ReferenceEquals(existing, value))
                return;

            value?.AssignParent(this);
            value?.InheritComments(existing);

            if (exists)
            {
                existing?.Parent = null;
                _values[slot] = value;
            }
            else
            {
                Append(key, value);
            }
        }
    }

    /// <inheritdoc />
    public override TomlValueKind GetValueKind() =>
        TomlValueKind.Table;

    /// <inheritdoc />
    /// <remarks>
    /// The value is attached only once the key has been accepted, so an add rejected because the key already exists
    /// leaves the value with the parent it had.
    /// </remarks>
    public void Add(string key, TomlNode? value)
    {
        ThrowHelper.ThrowIfNull(key);

        // A value already held under this key falls through to the map, which reports the duplicate key; a value held
        // anywhere else, under another key of this table included, is rejected before anything changes.
        if (value is not null && !(ReferenceEquals(value.Parent, this) && Slots.ContainsKey(key)))
            value.ThrowIfCannotJoin(this);

        Append(key, value);
        value?.AssignParent(this);
    }

    /// <inheritdoc />
    public void Add(KeyValuePair<string, TomlNode?> item) =>
        Add(item.Key, item.Value);

    /// <summary>
    /// Adds a member a parse has read: a node just built, which no container holds, under a key the table does not yet
    /// hold.
    /// </summary>
    /// <param name="key">The property name.</param>
    /// <param name="value">The node read for the member.</param>
    /// <remarks>
    /// The checks <see cref="Add(string, TomlNode?)" /> makes cannot fail for such a member: the node has no parent and
    /// no descendant that is this table, and the reader has rejected a repeated key, or the parse has rejected one that
    /// differs only in case, before the member is added. The member is therefore added as that method adds it, without
    /// the checks.
    /// </remarks>
    internal void AddParsed(string key, TomlNode value)
    {
        // A table nothing has looked up yet has no map of names to keep the member in; the first lookup builds it from
        // the names in order.
        int slot = ReserveSlot();
        _slots?.Add(key, slot);
        Place(key, value, slot);
        value.Parent = this;
    }

    /// <inheritdoc />
    public void Clear()
    {
        for (int position = 0; position < _order.Count; position++)
        {
            _values[SlotAt(position)]?.Parent = null;
        }

        _slots?.Clear();
        _order.Clear();
        Array.Clear(_values, 0, _slotCount);
        _slotCount = 0;
        _orderSlots = null;
    }

    /// <inheritdoc />
    public bool Contains(KeyValuePair<string, TomlNode?> item) =>
        Slots.TryGetValue(item.Key, out int slot) && EqualityComparer<TomlNode?>.Default.Equals(_values[slot], item.Value);

    /// <inheritdoc />
    public bool ContainsKey(string key) =>
        Slots.ContainsKey(key);

    /// <inheritdoc />
    public void CopyTo(KeyValuePair<string, TomlNode?>[] array, int arrayIndex)
    {
        ThrowHelper.ThrowIfArrayLengthIsInsufficient(array, arrayIndex, Count);

        foreach (KeyValuePair<string, TomlNode?> entry in this)
            array[arrayIndex++] = entry;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Entries are enumerated in insertion order.
    /// </remarks>
    public IEnumerator<KeyValuePair<string, TomlNode?>> GetEnumerator() =>
        new Enumerator(this);

    /// <inheritdoc />
    public bool Remove(string key)
    {
        if (!Slots.Remove(key, out int slot))
            return false;

        TomlNode? removed = _values[slot];
        RemoveSlot(key, slot);
        removed?.Parent = null;

        return true;
    }

    /// <inheritdoc />
    public bool Remove(KeyValuePair<string, TomlNode?> item)
    {
        Dictionary<string, int> slots = Slots;
        if (!slots.TryGetValue(item.Key, out int slot) || !EqualityComparer<TomlNode?>.Default.Equals(_values[slot], item.Value))
            return false;

        _ = slots.Remove(item.Key);
        RemoveSlot(item.Key, slot);
        item.Value?.Parent = null;

        return true;
    }

    /// <inheritdoc />
    public bool TryGetValue(string key, out TomlNode? value)
    {
        if (Slots.TryGetValue(key, out int slot))
        {
            value = _values[slot];
            return true;
        }

        value = null;
        return false;
    }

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
    public bool TryGetPropertyValue(string propertyName, out TomlNode? value) =>
        TryGetValue(propertyName, out value);

    /// <inheritdoc />
    public override void WriteTo(Utf8TomlWriter writer)
    {
        bool isDocument = writer.BeginDocument();
        TomlComments? comments = _comments;
        comments?.WriteLeading(writer);
        writer.WriteStartTable();
        comments?.WriteInline(writer);
        for (int position = 0; position < _order.Count; position++)
        {
            TomlNode? value = _values[SlotAt(position)];
            if (value is null)
                throw new TomlSerializationException(TomlResourceStrings.Op_NotSupported_NullNode);

            // The names of a table differ under its comparer, ordinal or ignoring case, and so differ as text.
            writer.WriteDistinctPropertyName(_order[position]);
            value.WriteTo(writer);
        }

        comments?.WriteTrailing(writer);
        writer.WriteEndTable();
        if (isDocument)
            writer.EndDocument();
    }

    /// <inheritdoc />
    public override TomlNode DeepClone()
    {
        // The clone must keep the source's property-name comparer so case-insensitive lookup semantics survive.
        var clone = new TomlObject(_comparer, Count);
        foreach (KeyValuePair<string, TomlNode?> entry in this)
            clone[entry.Key] = entry.Value?.DeepClone();

        clone._comments = _comments?.Clone();
        return clone;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// Thrown when a string or key in the subtree rooted at this table contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="TomlSerializationException">
    /// Thrown when the subtree rooted at this table contains a <see langword="null" /> entry, which has no TOML
    /// representation.
    /// </exception>
    public override string ToString() =>
        Encoding.UTF8.GetString(ToUtf8Bytes());

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();

    /// <inheritdoc />
    private protected override TomlComments EnsureComments() =>
        _comments ?? Interlocked.CompareExchange(ref _comments, new TomlComments(), null) ?? _comments;

    /// <summary>
    /// Returns the property-name comparer the supplied options select.
    /// </summary>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <returns><see cref="StringComparer.OrdinalIgnoreCase" /> or <see cref="StringComparer.Ordinal" />.</returns>
    private static StringComparer ComparerFor(TomlNodeOptions options) =>
        options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    /// Builds the map of property names to the slots of their values from the names in insertion order, unless another
    /// thread has just built it, and keeps it.
    /// </summary>
    /// <returns>The map the table keeps, which holds every member's name.</returns>
    /// <remarks>
    /// <para>
    /// The map is sized for the room the table was created with, as a map created with the table was, and holds each
    /// name under the slot of its value. Only a table whose members were added by a parse is without a map, and a parse
    /// adds no name twice, so building it throws nothing.
    /// </para>
    /// <para>
    /// The map is published whole, by an interlocked exchange that succeeds only while the table has none, so that
    /// threads reading a parsed table at once, as they may read any table, each either build a map and keep it or take
    /// the one another kept, and none sees a map partly built.
    /// </para>
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Dictionary<string, int> CreateSlots()
    {
        var slots = new Dictionary<string, int>(Math.Max(_order.Count, _values.Length), _comparer);
        for (int position = 0; position < _order.Count; position++)
            slots.Add(_order[position], SlotAt(position));

        return Interlocked.CompareExchange(ref _slots, slots, null) ?? slots;
    }

    /// <summary>
    /// Appends a member under a key the table does not hold, at the end of the insertion order.
    /// </summary>
    /// <param name="key">The property name.</param>
    /// <param name="value">The member's value.</param>
    /// <exception cref="ArgumentException">Thrown when the table already holds <paramref name="key" />.</exception>
    /// <remarks>
    /// The map takes the key first, so a duplicate key is rejected before anything else changes. A map this method
    /// builds is built before the slot is reserved, so that it is sized for the room the table had, as a map created
    /// with the table was.
    /// </remarks>
    private void Append(string key, TomlNode? value)
    {
        Dictionary<string, int> slots = Slots;
        int slot = ReserveSlot();
        slots.Add(key, slot);
        Place(key, value, slot);
    }

    /// <summary>
    /// Puts a member in a slot that <see cref="ReserveSlot" /> has made room for, at the end of the insertion order.
    /// </summary>
    /// <param name="key">The property name, which the map of names already holds when it has been built.</param>
    /// <param name="value">The member's value.</param>
    /// <param name="slot">The slot, which is <see cref="_slotCount" />.</param>
    private void Place(string key, TomlNode? value, int slot)
    {
        _values[slot] = value;
        _slotCount = slot + 1;
        if (_orderSlots is { } orderSlots)
        {
            int position = _order.Count;
            if (position == orderSlots.Length)
                Array.Resize(ref _orderSlots, position * 2);

            _orderSlots[position] = slot;
        }

        _order.Add(key);
    }

    /// <summary>
    /// Returns the slot the next member takes, making room for it first: by compacting the slots when removals have
    /// emptied at least half of them, and otherwise by doubling them.
    /// </summary>
    /// <returns>The slot, which is <see cref="_slotCount" />.</returns>
    private int ReserveSlot()
    {
        if (_slotCount < _values.Length)
            return _slotCount;

        int count = _order.Count;
        if (_orderSlots is { } orderSlots && count <= _slotCount / 2)
        {
            // Every member moves to the slot of its position, which needs no order map.
            var compacted = new TomlNode?[_values.Length];
            for (int position = 0; position < count; position++)
            {
                compacted[position] = _values[orderSlots[position]];

                // Every removal looked its name up, so the map of names exists whenever a removal has left a slot empty.
                _slots![_order[position]] = position;
            }

            _values = compacted;
            _slotCount = count;
            _orderSlots = null;
            return _slotCount;
        }

        Array.Resize(ref _values, Math.Max(_values.Length * 2, 4));
        return _slotCount;
    }

    /// <summary>
    /// Removes the member under a key the map no longer holds from the insertion order and empties its slot.
    /// </summary>
    /// <param name="key">
    /// The property name, which the property-name comparer matches to the name in the order list.
    /// </param>
    /// <param name="slot">The member's slot.</param>
    private void RemoveSlot(string key, int slot)
    {
        int position = _order.FindIndex(entry => _comparer.Equals(entry, key));
        int last = _order.Count - 1;
        if (_orderSlots is null && position < last)
        {
            // The first removal before the last member: the slots stay where they are, so the order needs a map of them.
            var orderSlots = new int[Math.Max(_order.Capacity, 4)];
            for (int i = 0; i <= last; i++)
                orderSlots[i] = i;

            _orderSlots = orderSlots;
        }

        _order.RemoveAt(position);
        _values[slot] = null;
        if (_orderSlots is { } map)
        {
            Array.Copy(map, position + 1, map, position, last - position);
        }
        else
        {
            // The last member of an unmapped table was in the last slot, which is freed for the next member.
            _slotCount--;
        }
    }

    /// <summary>
    /// Returns the slot that holds the value of the member at a position of the insertion order.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>The slot.</returns>
    private int SlotAt(int position) =>
        _orderSlots is { } orderSlots ? orderSlots[position] : position;
}
