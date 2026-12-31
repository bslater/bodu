// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Array.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

// The mutable node tree's array, shared by Bencode and TOML, whose arrays differ only in the writer calls that open and
// close them and in how ToString renders the encoded bytes. FormatArray, FormatNode, FormatValueKind, and FormatWriter
// are each package's array node, node base, value kind, and writer.
#if BENCODE || TOML
#if TOML
using System.Buffers;
#endif
using System.Collections;
using System.Text;
#if TOML
using Bodu.Text.Toml.Writer;
#endif

#if BENCODE
namespace Bodu.Text.Bencode.Nodes;

/// <summary>
/// Represents a mutable Bencode (BEP 3) list as an ordered, index-addressable collection of child nodes.
/// </summary>
/// <remarks>
/// Elements are kept in insertion order, which is also the order in which they are serialized. An element may be
/// <see langword="null" /> in memory, but a list containing a <see langword="null" /> element cannot be written because
/// Bencode has no null token. Adding a node that already belongs to a container, this one included, or adding the list
/// to itself or to one of its own descendants, throws an <see cref="InvalidOperationException" />; removing or
/// replacing an element detaches it, clearing its <see cref="BencodeNode.Parent" /> so it can be added to another
/// container.
/// <example>
/// <code language="csharp">
///<![CDATA[
/// var files = new BencodeArray(
///     BencodeValue.Create("a.txt"),
///     BencodeValue.Create("b.txt"));
/// files.Add(BencodeValue.Create("c.txt"));
///
/// var root = new BencodeObject { ["files"] = files };
/// byte[] encoded = root.ToByteArray();   // d5:filesl5:a.txt5:b.txt5:c.txtee
///]]>
/// </code>
/// </example>
/// </remarks>
public sealed class BencodeArray
    : BencodeNode, IList<BencodeNode?>
{
    /// <summary>The backing list of child nodes, in order.</summary>
    private readonly List<BencodeNode?> _items;

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeArray" /> class that is empty.
    /// </summary>
    public BencodeArray()
    {
        _items = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeArray" /> class containing the supplied items in order.
    /// </summary>
    /// <param name="items">The initial elements.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="items" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when an element already belongs to a container, or appears in <paramref name="items" /> more than once.
    /// </exception>
    /// <remarks>
    /// When an item is rejected, construction fails and every item is left with the parent it had before, so the items
    /// can be added elsewhere.
    /// </remarks>
    public BencodeArray(params BencodeNode?[] items)
    {
        ThrowHelper.ThrowIfNull(items);

        _items = new List<BencodeNode?>(items.Length);
        AddInitialItems(items);
    }
#else
namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Represents a mutable TOML array as an ordered, index-addressable collection of child nodes.
/// </summary>
/// <remarks>
/// Elements are kept in insertion order, which is also the order in which they are serialized. An element may be
/// <see langword="null" /> in memory, but an array containing a <see langword="null" /> element cannot be written
/// because TOML has no null token. Adding a node that already belongs to a container, this one included, or adding the
/// array to itself or to one of its own descendants, throws an <see cref="InvalidOperationException" />; removing or
/// replacing an element detaches it, clearing its <see cref="TomlNode.Parent" /> so it can be added to another
/// container.
/// <example>
/// <code language="csharp">
///<![CDATA[
/// var tags = new TomlArray(TomlValue.Create("a"), TomlValue.Create("b"));
/// tags.Add(TomlValue.Create("c"));
///
/// var root = new TomlObject { ["tags"] = tags };
/// byte[] utf8 = root.ToUtf8Bytes();   // tags = [ "a", "b", "c" ]
///]]>
/// </code>
/// </example>
/// </remarks>
public sealed class TomlArray
    : TomlNode, IList<TomlNode?>
{
    /// <summary>The backing list of child nodes, in order.</summary>
    private readonly List<TomlNode?> _items;

    /// <summary>The comments of the array; <see langword="null" /> until it is given or asked for any.</summary>
    private TomlComments? _comments;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlArray" /> class that is empty.
    /// </summary>
    public TomlArray()
    {
        _items = [];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlArray" /> class containing the supplied items in order.
    /// </summary>
    /// <param name="items">The initial elements.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="items" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when an element already belongs to a container, or appears in <paramref name="items" /> more than once.
    /// </exception>
    /// <remarks>
    /// When an item is rejected, construction fails and every item is left with the parent it had before, so the items
    /// can be added elsewhere.
    /// </remarks>
    public TomlArray(params TomlNode?[] items)
    {
        ThrowHelper.ThrowIfNull(items);

        _items = new List<TomlNode?>(items.Length);
        AddInitialItems(items);
    }
#endif

    /// <inheritdoc />
    public int Count =>
        _items.Count;

    /// <inheritdoc />
    public bool IsReadOnly =>
        false;

#if TOML
    /// <summary>
    /// Gets the comments at the end of the array, after its last element.
    /// </summary>
    /// <value>
    /// The comments in order, each the text after its <c>#</c>. The list is empty when there are none, and can be
    /// changed.
    /// </value>
    /// <remarks>
    /// The text is written as that of <see cref="TomlNode.LeadingComments" /> is. An array that holds a comment is
    /// written with one element per line.
    /// </remarks>
    public IList<string> TrailingComments =>
        EnsureComments().EnsureTrailing();

    /// <inheritdoc />
    private protected override TomlComments? Comments =>
        _comments;
#endif

    /// <summary>
    /// Gets or sets the element at the specified index.
    /// </summary>
    /// <param name="index">The zero-based index of the element.</param>
    /// <value>The element at <paramref name="index" />, which may be <see langword="null" />.</value>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="index" /> is outside the bounds of the array.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the assigned node already belongs to a container, this array included, and is not the element at
    /// <paramref name="index" />; or when the assigned node is this array or one of its ancestors.
    /// </exception>
    /// <remarks>
    /// Assigning over an existing element detaches the replaced node, clearing its <see cref="FormatNode.Parent" />.
    /// Assigning an element over itself leaves the array unchanged.
    /// </remarks>
    public new FormatNode? this[int index]
    {
        get => _items[index];
        set
        {
            FormatNode? existing = _items[index];
            if (ReferenceEquals(existing, value))
                return;

            value?.AssignParent(this);
#if TOML
            value?.InheritComments(existing);
#endif
            existing?.Parent = null;

            _items[index] = value;
        }
    }

    /// <inheritdoc />
    public override FormatValueKind GetValueKind() =>
        FormatValueKind.Array;

    /// <inheritdoc />
    public void Add(FormatNode? item)
    {
        item?.AssignParent(this);
        _items.Add(item);
    }

    /// <inheritdoc />
    public void Clear()
    {
        foreach (FormatNode? item in _items)
        {
            item?.Parent = null;
        }

        _items.Clear();
    }

    /// <inheritdoc />
    public bool Contains(FormatNode? item) =>
        _items.Contains(item);

    /// <inheritdoc />
    public void CopyTo(FormatNode?[] array, int arrayIndex) =>
        _items.CopyTo(array, arrayIndex);

    /// <inheritdoc />
    public IEnumerator<FormatNode?> GetEnumerator() =>
        _items.GetEnumerator();

    /// <inheritdoc />
    public int IndexOf(FormatNode? item) =>
        _items.IndexOf(item);

    /// <inheritdoc />
    /// <remarks>
    /// The item is attached only once it has been inserted, so an insert rejected because the index is outside the
    /// array leaves the item with the parent it had.
    /// </remarks>
    public void Insert(int index, FormatNode? item)
    {
        item?.ThrowIfCannotJoin(this);

        _items.Insert(index, item);
        item?.AssignParent(this);
    }

    /// <inheritdoc />
    public bool Remove(FormatNode? item)
    {
        if (!_items.Remove(item))
            return false;

        item?.Parent = null;

        return true;
    }

    /// <inheritdoc />
    public void RemoveAt(int index)
    {
        FormatNode? removed = _items[index];
        _items.RemoveAt(index);

        removed?.Parent = null;
    }

    /// <inheritdoc />
    public override void WriteTo(FormatWriter writer)
    {
#if BENCODE
        writer.WriteStartList();
#else
        bool holdsOnlyTables = HoldsOnlyTables();
        TomlComments? comments = _comments;
        comments?.WriteLeading(writer);
        if (holdsOnlyTables)
            comments?.WriteInlineAbove(writer);

        WriteArray(writer, holdsOnlyTables);
        if (!holdsOnlyTables)
            comments?.WriteInline(writer);
    }

    /// <summary>
    /// Writes the array without the comments around it.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <param name="holdsOnlyTables">Whether the array is an array of tables.</param>
    private void WriteArray(FormatWriter writer, bool holdsOnlyTables)
    {
        // Said before the first element, so that a writer rendering the document writes each table as it arrives. It
        // would otherwise see a table and have to buffer the array until it ends, in case another kind of value followed.
        if (holdsOnlyTables)
            writer.WriteStartArrayOfTables();
        else
            writer.WriteStartArray();
#endif
        foreach (FormatNode? item in _items)
        {
            if (item is null)
                throw new FormatSerializationException(FormatResourceStrings.Op_NotSupported_NullNode);

            item.WriteTo(writer);
        }

#if BENCODE
        writer.WriteEndList();
#else
        _comments?.WriteTrailing(writer);
        writer.WriteEndArray();
#endif
    }

    /// <inheritdoc />
    public override FormatNode DeepClone()
    {
        var clone = new FormatArray();
        foreach (FormatNode? item in _items)
            clone.Add(item?.DeepClone());

#if TOML
        clone._comments = _comments?.Clone();
#endif
        return clone;
    }

#if BENCODE
    /// <inheritdoc />
    public override string ToString() =>
        Encoding.Latin1.GetString(ToByteArray());
#else
    /// <inheritdoc />
    /// <remarks>
    /// The array is rendered in the inline form a document writes for it after a member's key, <c>[v1, v2]</c> with
    /// every element inline, rather than through <see cref="TomlNode.ToUtf8Bytes()" />, which rejects it because a TOML
    /// document's root must be a table.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when a string or key in the subtree rooted at this array contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="TomlSerializationException">
    /// Thrown when the subtree rooted at this array contains a <see langword="null" /> entry, which has no TOML
    /// representation.
    /// </exception>
    public override string ToString()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new FormatWriter(buffer);
        writer.WriteStartInlineValue();
        WriteArray(writer, HoldsOnlyTables());
        writer.WriteEndInlineValue();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
#endif

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
#if TOML

    /// <inheritdoc />
    private protected override TomlComments EnsureComments() =>
        _comments ?? Interlocked.CompareExchange(ref _comments, new TomlComments(), null) ?? _comments;

    /// <summary>
    /// Determines whether the array holds at least one element and nothing but tables, which makes it an array of
    /// tables.
    /// </summary>
    /// <returns><see langword="true" /> when every element of a non-empty array is a table.</returns>
    private bool HoldsOnlyTables()
    {
        foreach (TomlNode? item in _items)
        {
            if (item is not TomlObject)
                return false;
        }

        return _items.Count > 0;
    }

    /// <summary>
    /// Reserves room for at least the supplied number of elements, which a parse knows before it reads them.
    /// </summary>
    /// <param name="capacity">The number of elements the array is to hold.</param>
    /// <remarks>
    /// Reserving the elements' room up front spares the backing list the growth it would otherwise go through; it
    /// changes nothing the array holds or does. It is a method rather than a constructor taking a count because an
    /// integer converts implicitly to a node, so such a constructor would capture a call that means an array of one
    /// integer.
    /// </remarks>
    internal void EnsureCapacity(int capacity) =>
        _items.EnsureCapacity(capacity);

    /// <summary>
    /// Adds an element a parse has read: a node just built, which no container holds and which is not this array or one
    /// of its ancestors.
    /// </summary>
    /// <param name="item">The node read for the element.</param>
    /// <remarks>
    /// The checks <see cref="Add" /> makes cannot fail for such an element, so it is added as that method adds it,
    /// without them.
    /// </remarks>
    internal void AddParsed(FormatNode item)
    {
        item.Parent = this;
        _items.Add(item);
    }
#endif

    /// <summary>
    /// Adds the constructor's initial items in order, releasing every item already added when one is rejected.
    /// </summary>
    /// <param name="items">The initial elements.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when an element already belongs to a container, or appears in <paramref name="items" /> more than once.
    /// </exception>
    private void AddInitialItems(FormatNode?[] items)
    {
        try
        {
            foreach (FormatNode? item in items)
                Add(item);
        }
        catch
        {
            // The array is abandoned, so the items it already holds are released; the item that failed was never
            // attached.
            Clear();
            throw;
        }
    }
}
#endif
