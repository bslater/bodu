// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeNode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Unicode;
using Bodu.Text.Bencode.Reader;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode.Nodes;

/// <summary>
/// Represents a single node in a mutable Bencode (BEP 3) document object model, serving as the base for the three
/// concrete node kinds - <see cref="BencodeObject" />, <see cref="BencodeArray" />, and <see cref="BencodeValue" />.
/// </summary>
/// <remarks>
/// <para>
/// A node tree is editable in place: containers expose the standard collection surfaces, scalar values can be replaced,
/// and any node can be re-serialized to canonical Bencode through <see cref="WriteTo" /> or <see cref="ToByteArray" />.
/// Bencode has no boolean, null, or floating-point values, so the model defines only the four value kinds the format
/// supports; in particular there is no null node, so a tree that still contains a <see langword="null" /> entry cannot
/// be written.
/// </para>
/// <para>
/// Each node has at most one parent, and appears in it once. Adding a node that already belongs to a container, the
/// same one included, throws an <see cref="InvalidOperationException" />, as does adding a container to itself or to
/// one of its own descendants, which would make the tree a cycle.
/// </para>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// // Parse, edit in place, and re-serialize to canonical Bencode.
/// BencodeNode? root = BencodeNode.Parse("d3:cowi42ee"u8);
/// BencodeObject dict = root!.AsObject();
///
/// long age = dict["cow"]!.AsValue().GetValue<long>();   // 42
/// dict["pig"] = BencodeValue.Create("oink");
///
/// byte[] bytes = dict.ToByteArray();   // "d3:cow i42e 3:pig 4:oink e" (sorted)
///]]>
/// </code>
/// </example>
/// </remarks>
public abstract class BencodeNode
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BencodeNode" /> class.
    /// </summary>
    /// <remarks>
    /// The constructor is accessible only within this assembly, which closes derivation to the three concrete node
    /// kinds defined alongside it.
    /// </remarks>
    private protected BencodeNode()
    {
    }

    /// <summary>
    /// Gets the node that contains this node, or <see langword="null" /> when this node is the root of its tree.
    /// </summary>
    /// <value>The containing node, or <see langword="null" /> for a root node.</value>
    public BencodeNode? Parent { get; internal set; }

    /// <summary>
    /// Gets the topmost node of the tree this node belongs to.
    /// </summary>
    /// <value>The root node reached by following <see cref="Parent" /> until it is <see langword="null" />.</value>
    public BencodeNode Root
    {
        get
        {
            BencodeNode current = this;
            while (current.Parent is { } parent)
                current = parent;

            return current;
        }
    }

    /// <summary>
    /// Gets or sets the element at the specified index, treating this node as a <see cref="BencodeArray" />.
    /// </summary>
    /// <param name="index">The zero-based index of the element.</param>
    /// <value>The element at <paramref name="index" />, which may be <see langword="null" />.</value>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="BencodeArray" />.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="index" /> is outside the bounds of the array.
    /// </exception>
    public BencodeNode? this[int index]
    {
        get => AsArray()[index];
        set => AsArray()[index] = value;
    }

    /// <summary>
    /// Gets or sets the value associated with the specified property name, treating this node as a
    /// <see cref="BencodeObject" />.
    /// </summary>
    /// <param name="propertyName">The property name to look up.</param>
    /// <value>The value associated with <paramref name="propertyName" />, which may be <see langword="null" />.</value>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="BencodeObject" />.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="propertyName" /> is <see langword="null" />.
    /// </exception>
    public BencodeNode? this[string propertyName]
    {
        get => AsObject()[propertyName];
        set => AsObject()[propertyName] = value;
    }

    /// <summary>
    /// Returns this node as a <see cref="BencodeObject" />.
    /// </summary>
    /// <returns>This node cast to <see cref="BencodeObject" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="BencodeObject" />.
    /// </exception>
    public BencodeObject AsObject() =>
        this as BencodeObject
            ?? throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_NodeNotObject, GetValueKind()));

    /// <summary>
    /// Returns this node as a <see cref="BencodeArray" />.
    /// </summary>
    /// <returns>This node cast to <see cref="BencodeArray" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="BencodeArray" />.
    /// </exception>
    public BencodeArray AsArray() =>
        this as BencodeArray
            ?? throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_NodeNotArray, GetValueKind()));

    /// <summary>
    /// Returns this node as a <see cref="BencodeValue" />.
    /// </summary>
    /// <returns>This node cast to <see cref="BencodeValue" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="BencodeValue" />.
    /// </exception>
    public BencodeValue AsValue() =>
        this as BencodeValue
            ?? throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Op_Invalid_NodeNotValue, GetValueKind()));

    /// <summary>
    /// Gets the kind of value this node represents.
    /// </summary>
    /// <returns>The <see cref="BencodeValueKind" /> of this node.</returns>
    public abstract BencodeValueKind GetValueKind();

    /// <summary>
    /// Returns the scalar value of this node converted to the requested type, treating this node as a
    /// <see cref="BencodeValue" />.
    /// </summary>
    /// <typeparam name="T">The type to convert the scalar value to.</typeparam>
    /// <returns>The converted scalar value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="BencodeValue" />, or its stored value cannot be converted to
    /// <typeparamref name="T" />.
    /// </exception>
    public T GetValue<T>() =>
        AsValue().GetValue<T>();

    /// <summary>
    /// Writes the canonical Bencode encoding of this node to the supplied writer.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when the subtree rooted at this node contains a <see langword="null" /> entry, which has no Bencode
    /// representation.
    /// </exception>
    public abstract void WriteTo(Utf8BencodeWriter writer);

    /// <summary>
    /// Serializes this node to a new canonical Bencode byte array.
    /// </summary>
    /// <returns>The Bencode encoding of this node.</returns>
    /// <exception cref="BencodeSerializationException">
    /// Thrown when the subtree rooted at this node contains a <see langword="null" /> entry, which has no Bencode
    /// representation.
    /// </exception>
    public byte[] ToByteArray()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8BencodeWriter(buffer);
        WriteTo(writer);
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Parses a single Bencode document into a node tree.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <returns>The root node of the parsed tree.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when <paramref name="data" /> is empty or is not valid canonical Bencode, or when it holds a dictionary
    /// key that is not valid UTF-8 text, which a <see cref="BencodeObject" /> key requires.
    /// </exception>
    /// <remarks>
    /// The underlying reader enforces the canonical grammar - a single root value, ascending unique dictionary keys,
    /// and no trailing bytes - so a successful parse round-trips byte-for-byte through <see cref="ToByteArray" />.
    /// </remarks>
    public static BencodeNode? Parse(ReadOnlySpan<byte> data) =>
        Parse(data, default);

    /// <summary>
    /// Parses a single Bencode document into a node tree, using the supplied options for every object created while
    /// parsing.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <returns>The root node of the parsed tree.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when <paramref name="data" /> is empty or is not valid canonical Bencode; when it holds a dictionary key
    /// that is not valid UTF-8 text, which a <see cref="BencodeObject" /> key requires; or when
    /// <paramref name="options" /> selects case-insensitive lookups and a dictionary holds two keys that differ only in
    /// case.
    /// </exception>
    /// <remarks>
    /// Every <see cref="BencodeObject" /> materialized while parsing adopts the comparison selected by
    /// <paramref name="options" />, so a case-insensitive parse yields a tree whose dictionary lookups ignore case.
    /// Such a tree cannot hold two keys of one dictionary that differ only in case, so the parse throws at the second
    /// of them rather than keep only one of their values.
    /// </remarks>
    public static BencodeNode? Parse(ReadOnlySpan<byte> data, BencodeNodeOptions options) =>
        Parse(data, options, default);

    /// <summary>
    /// Parses a single Bencode document into a node tree, using the supplied node options for every object created
    /// while parsing and the supplied document options for the parse itself.
    /// </summary>
    /// <param name="data">The Bencode source bytes.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <param name="documentOptions">The document options controlling depth and dictionary-key leniency.</param>
    /// <returns>The root node of the parsed tree.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when <paramref name="data" /> is empty or is not a single Bencode value acceptable under
    /// <paramref name="documentOptions" />; when it holds a dictionary key that is not valid UTF-8 text, which a
    /// <see cref="BencodeObject" /> key requires; or when <paramref name="options" /> selects case-insensitive lookups
    /// and a dictionary holds two keys that differ only in case.
    /// </exception>
    /// <remarks>
    /// When <see cref="Document.BencodeDocumentOptions.AllowDuplicateKeys" /> is set, repeated keys collapse into the
    /// dictionary-backed <see cref="BencodeObject" /> with the last occurrence winning. Two keys that differ only in
    /// case are not a repeated key, so a case-insensitive parse rejects them even then.
    /// </remarks>
    public static BencodeNode? Parse(ReadOnlySpan<byte> data, BencodeNodeOptions options, Document.BencodeDocumentOptions documentOptions)
    {
        var reader = new Utf8BencodeReader(data, new BencodeReaderOptions
        {
            MaxDepth = documentOptions.MaxDepth,
            AllowUnsortedKeys = documentOptions.AllowUnsortedKeys,
            AllowDuplicateKeys = documentOptions.AllowDuplicateKeys,
        });
        if (!reader.Read())
            throw new BencodeFormatException(BencodeResourceStrings.Format_Invalid_BencodeUnexpectedEndOfData, 0);

        BencodeNode node = ReadFrom(ref reader, options);

        // The reader rejects trailing bytes on the next Read, completing single-root validation.
        reader.Read();

        return node;
    }

    /// <summary>
    /// Reads a node from the reader, which must be positioned on the first token of the value to read.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <returns>The node read from the reader.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the reader is positioned on an unexpected token.
    /// </exception>
    /// <remarks>
    /// On return the reader is positioned on the value's last token (the scalar token itself, or the container's end
    /// token), matching the read-positioning contract the serializer's converters observe. Objects are created with the
    /// default, case-sensitive comparison.
    /// </remarks>
    internal static BencodeNode ReadFrom(ref Utf8BencodeReader reader) =>
        ReadFrom(ref reader, default);

    /// <summary>
    /// Reads a node from the reader, which must be positioned on the first token of the value to read, materializing
    /// every object with the comparison selected by the supplied options.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <returns>The node read from the reader.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the reader is positioned on an unexpected token.
    /// </exception>
    /// <remarks>
    /// On return the reader is positioned on the value's last token (the scalar token itself, or the container's end
    /// token), matching the read-positioning contract the serializer's converters observe.
    /// </remarks>
    internal static BencodeNode ReadFrom(ref Utf8BencodeReader reader, BencodeNodeOptions options) =>
        ReadFrom(ref reader, options, null);

    /// <summary>
    /// Reads a node from the reader as <see cref="ReadFrom(ref Utf8BencodeReader, BencodeNodeOptions)" /> does, given a
    /// node read just before that it is likely to resemble.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <param name="similar">
    /// The value before it in its container, or its counterpart in the container before its own, or
    /// <see langword="null" /> when there is none. It is only read, and makes no difference to the node returned.
    /// </param>
    /// <returns>The node read from the reader.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when the reader is positioned on an unexpected token.
    /// </exception>
    private static BencodeNode ReadFrom(ref Utf8BencodeReader reader, BencodeNodeOptions options, BencodeNode? similar)
    {
        switch (reader.TokenType)
        {
            case BencodeTokenType.Integer:
                return reader.TryGetInt64(out long integer)
                    ? BencodeValue.Create(integer)
                    : BencodeValue.Create(reader.GetUInt64());

            case BencodeTokenType.ByteString:
                return BencodeValue.Create(reader.ValueSpan);

            case BencodeTokenType.StartList:
            {
                var array = new BencodeArray();
                BencodeNode? previous = similar is BencodeArray { Count: > 0 } similarArray ? similarArray[^1] : null;
                while (reader.Read() && reader.TokenType != BencodeTokenType.EndList)
                {
                    previous = ReadFrom(ref reader, options, previous);
                    array.Add(previous);
                }

                return array;
            }

            case BencodeTokenType.StartDictionary:
                return options.PropertyNameCaseInsensitive || reader.AllowsDuplicateKeys
                    ? ReadMergingDictionary(ref reader, options)
                    : ReadDictionary(ref reader, options, similar as BencodeObject);

            default:
                throw new BencodeFormatException(
                    string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Format_Invalid_BencodeUnexpectedToken, reader.TokenType, reader.TokenStartIndex),
                    reader.TokenStartIndex);
        }
    }

    /// <summary>
    /// Reads a dictionary whose keys the reader has made sure are distinct, so that each is a property of its own.
    /// </summary>
    /// <param name="reader">The reader positioned on the dictionary's start token.</param>
    /// <param name="options">The node options, under which names are compared with regard to case.</param>
    /// <param name="similar">
    /// The dictionary read before this one where this one stands, or <see langword="null" /> when there is none.
    /// </param>
    /// <returns>The object read from the reader.</returns>
    /// <exception cref="BencodeFormatException">Thrown when a key is not valid UTF-8 text.</exception>
    /// <remarks>
    /// The dictionaries of a list, such as the files of a torrent, mostly have the same keys in the same order. Each
    /// key is therefore compared with the next of the similar dictionary's, and with the one after that in case this
    /// dictionary leaves one out, and a match is that key's string rather than another copy of it. Only an ASCII key
    /// matches, so a matched key needs no check that it is valid UTF-8.
    /// </remarks>
    private static BencodeObject ReadDictionary(ref Utf8BencodeReader reader, BencodeNodeOptions options, BencodeObject? similar)
    {
        ReadOnlySpan<KeyValuePair<string, BencodeNode?>> expected = similar is null ? default : similar.ParsedProperties;
        var obj = new BencodeObject(expected.Length);
        BencodeNode? previous = null;
        while (reader.Read() && reader.TokenType != BencodeTokenType.EndDictionary)
        {
            ReadOnlySpan<byte> name = reader.ValueSpan;
            string key;
            if (!expected.IsEmpty && Ascii.Equals(name, expected[0].Key))
            {
                key = expected[0].Key;
                previous = expected[0].Value;
                expected = expected[1..];
            }
            else if (expected.Length > 1 && Ascii.Equals(name, expected[1].Key))
            {
                key = expected[1].Key;
                previous = expected[1].Value;
                expected = expected[2..];
            }
            else
            {
                key = ReadKey(ref reader);
            }

            reader.Read();
            previous = ReadFrom(ref reader, options, previous);
            obj.AddParsed(key, previous);
        }

        return obj;
    }

    /// <summary>
    /// Reads a dictionary two of whose keys may name one property: the same key twice, when the reader allows that, or
    /// keys that differ only by case, when the options compare names without regard to it.
    /// </summary>
    /// <param name="reader">The reader positioned on the dictionary's start token.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <returns>The object read from the reader.</returns>
    /// <exception cref="BencodeFormatException">
    /// Thrown when a key is not valid UTF-8 text, or differs only by case from another that the options merge it with.
    /// </exception>
    private static BencodeObject ReadMergingDictionary(ref Utf8BencodeReader reader, BencodeNodeOptions options)
    {
        var obj = new BencodeObject(options);
        while (reader.Read() && reader.TokenType != BencodeTokenType.EndDictionary)
        {
            // An exact repeat reaches here only when duplicate keys are allowed, and collapses with the last occurrence
            // winning. A different key that ignoring case merges with an earlier one is refused instead: keeping either
            // value would silently lose the other.
            string key = ReadKey(ref reader);
            if (options.PropertyNameCaseInsensitive && obj.ContainsKey(key) && !obj.Keys.Contains(key, StringComparer.Ordinal))
            {
                throw new BencodeFormatException(
                    string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Format_Invalid_BencodeNodeKeyCaseCollision, key, reader.TokenStartIndex),
                    reader.TokenStartIndex);
            }

            reader.Read();
            obj[key] = ReadFrom(ref reader, options, null);
        }

        return obj;
    }

    /// <summary>
    /// Decodes the key the reader is positioned on.
    /// </summary>
    /// <param name="reader">The reader positioned on a property name.</param>
    /// <returns>The key's text.</returns>
    /// <exception cref="BencodeFormatException">Thrown when the key is not valid UTF-8 text.</exception>
    /// <remarks>
    /// A key that is not valid UTF-8 would decode with U+FFFD, which alters it and can merge it with another key, so it
    /// is refused rather than changed.
    /// </remarks>
    private static string ReadKey(ref Utf8BencodeReader reader)
    {
        if (!Utf8.IsValid(reader.ValueSpan))
        {
            throw new BencodeFormatException(
                string.Format(CultureInfo.CurrentCulture, BencodeResourceStrings.Format_Invalid_BencodeNodeKeyNotUtf8, reader.TokenStartIndex),
                reader.TokenStartIndex);
        }

        return reader.GetString();
    }

    /// <summary>
    /// Creates a deep copy of this node and its entire subtree.
    /// </summary>
    /// <returns>An independent clone with no parent.</returns>
    public abstract BencodeNode DeepClone();

    /// <summary>
    /// Computes the path from the root of this node's tree to this node.
    /// </summary>
    /// <returns>
    /// The JSONPath-style path: <c>$</c> for a root node, with <c>[n]</c> segments for array indices and <c>.name</c>
    /// segments for object keys. A key containing characters other than ASCII letters, digits, and underscores is
    /// rendered as a quoted <c>['name']</c> segment.
    /// </returns>
    public string GetPath()
    {
        if (Parent is null)
            return "$";

        List<string> segments = [];
        BencodeNode current = this;
        while (current.Parent is { } parent)
        {
            segments.Add(GetPathSegment(parent, current));
            current = parent;
        }

        segments.Reverse();
        return "$" + string.Concat(segments);
    }

    /// <summary>
    /// Replaces this node within its parent container with the supplied value, detaching this node. The implicit
    /// conversions from <see langword="string" />, integers, and byte arrays let scalars be passed directly.
    /// </summary>
    /// <param name="value">
    /// The replacement node, or <see langword="null" /> to clear the slot this node occupies.
    /// </param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="value" /> already belongs to a container, this node's parent included, and is not
    /// this node itself, or when <paramref name="value" /> is this node's parent or one of its ancestors.
    /// </exception>
    /// <remarks>
    /// When this node has no parent the call does nothing. After a successful replacement this node's
    /// <see cref="Parent" /> is <see langword="null" /> and it can be added to another container.
    /// </remarks>
    public void ReplaceWith(BencodeNode? value)
    {
        switch (Parent)
        {
            case BencodeObject obj:
                foreach (KeyValuePair<string, BencodeNode?> entry in obj)
                {
                    if (ReferenceEquals(entry.Value, this))
                    {
                        obj[entry.Key] = value;
                        return;
                    }
                }

                return;

            case BencodeArray array:
                array[array.IndexOf(this)] = value;
                return;

            default:
                return;
        }
    }

    /// <summary>
    /// Formats the path segment that addresses <paramref name="child" /> within <paramref name="parent" />.
    /// </summary>
    /// <param name="parent">The containing node.</param>
    /// <param name="child">The child whose segment is produced.</param>
    /// <returns>An index segment for an array parent, or a key segment for an object parent.</returns>
    private static string GetPathSegment(BencodeNode parent, BencodeNode child)
    {
        if (parent is BencodeArray array)
            return "[" + array.IndexOf(child).ToString(CultureInfo.InvariantCulture) + "]";

        var obj = (BencodeObject)parent;
        foreach (KeyValuePair<string, BencodeNode?> entry in obj)
        {
            if (ReferenceEquals(entry.Value, child))
                return FormatKeySegment(entry.Key);
        }

        // Unreachable while the single-parent invariant holds: a child always appears in its parent.
        return string.Empty;
    }

    /// <summary>
    /// Formats an object key as a path segment, quoting keys that contain characters outside ASCII letters, digits, and
    /// underscores.
    /// </summary>
    /// <param name="key">The object key.</param>
    /// <returns>A <c>.name</c> segment for simple keys; otherwise a quoted <c>['name']</c> segment.</returns>
    private static string FormatKeySegment(string key)
    {
        bool simple = key.Length > 0;
        foreach (char c in key)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '_')
            {
                simple = false;
                break;
            }
        }

        return simple
            ? "." + key
            : "['" + key.Replace("'", "\\'", StringComparison.Ordinal) + "']";
    }

    /// <summary>
    /// Determines whether two node trees are structurally equal.
    /// </summary>
    /// <param name="node1">The first node, which may be <see langword="null" />.</param>
    /// <param name="node2">The second node, which may be <see langword="null" />.</param>
    /// <returns>
    /// <see langword="true" /> when both nodes are <see langword="null" /> or represent the same value kind with equal
    /// content; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// Integers compare by value and byte strings by byte sequence. Arrays compare element-wise in order, and objects
    /// compare by key set with equal values, independently of in-memory key order.
    /// </remarks>
    public static bool DeepEquals(BencodeNode? node1, BencodeNode? node2)
    {
        if (ReferenceEquals(node1, node2))
            return true;
        if (node1 is null || node2 is null)
            return false;

        BencodeValueKind kind = node1.GetValueKind();
        if (kind != node2.GetValueKind())
            return false;

        return kind switch
        {
            BencodeValueKind.Integer => node1.AsValue().IntegerEquals(node2.AsValue()),
            BencodeValueKind.ByteString => node1.AsValue().GetValue<byte[]>().AsSpan().SequenceEqual(node2.AsValue().GetValue<byte[]>()),
            BencodeValueKind.Array => ArrayEquals(node1.AsArray(), node2.AsArray()),
            _ => ObjectEquals(node1.AsObject(), node2.AsObject()),
        };
    }

    /// <summary>
    /// Returns a string representation of this node.
    /// </summary>
    /// <returns>A textual rendering of this node.</returns>
    public abstract override string ToString();

    /// <summary>
    /// Creates a <see cref="BencodeValue" /> that wraps the supplied string as a byte string.
    /// </summary>
    /// <param name="value">The string to wrap.</param>
    public static implicit operator BencodeNode(string value) =>
        BencodeValue.Create(value);

    /// <summary>
    /// Creates a <see cref="BencodeValue" /> that wraps the supplied 64-bit integer.
    /// </summary>
    /// <param name="value">The integer to wrap.</param>
    public static implicit operator BencodeNode(long value) =>
        BencodeValue.Create(value);

    /// <summary>
    /// Creates a <see cref="BencodeValue" /> that wraps the supplied 32-bit integer.
    /// </summary>
    /// <param name="value">The integer to wrap.</param>
    public static implicit operator BencodeNode(int value) =>
        BencodeValue.Create(value);

    /// <summary>
    /// Creates a <see cref="BencodeValue" /> that wraps the supplied unsigned 64-bit integer, permitting the full
    /// <see cref="ulong" /> range.
    /// </summary>
    /// <param name="value">The unsigned integer to wrap.</param>
    public static implicit operator BencodeNode(ulong value) =>
        BencodeValue.Create(value);

    /// <summary>
    /// Creates a <see cref="BencodeValue" /> that wraps the supplied byte array as a byte string.
    /// </summary>
    /// <param name="value">The byte array to wrap.</param>
    public static implicit operator BencodeNode(byte[] value) =>
        BencodeValue.Create(value);

    /// <summary>
    /// Reads the scalar value of the supplied node as a 64-bit integer.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not an integer-valued <see cref="BencodeValue" />.
    /// </exception>
    public static explicit operator long(BencodeNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<long>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a 32-bit integer.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not an integer-valued <see cref="BencodeValue" />.
    /// </exception>
    public static explicit operator int(BencodeNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<int>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as an unsigned 64-bit integer.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a non-negative integer-valued <see cref="BencodeValue" />.
    /// </exception>
    public static explicit operator ulong(BencodeNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<ulong>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a string, decoding the byte string as UTF-8.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a byte-string <see cref="BencodeValue" />.
    /// </exception>
    public static explicit operator string(BencodeNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<string>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a byte array.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a byte-string <see cref="BencodeValue" />.
    /// </exception>
    public static explicit operator byte[](BencodeNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<byte[]>();
    }

    /// <summary>
    /// Assigns this node's parent, enforcing the rule that a node belongs to at most one container and appears in it
    /// once.
    /// </summary>
    /// <param name="parent">The container taking ownership of this node.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node already belongs to a container, <paramref name="parent" /> included, or is
    /// <paramref name="parent" /> or one of its ancestors.
    /// </exception>
    internal void AssignParent(BencodeNode parent)
    {
        ThrowIfCannotJoin(parent);
        Parent = parent;
    }

    /// <summary>
    /// Enforces the rules a node must meet to join a container, without assigning the parent, so that a container can
    /// check a node before it commits to holding it: the node belongs to no container yet, and it is neither the
    /// container nor one of the container's ancestors, either of which would make the tree a cycle.
    /// </summary>
    /// <param name="parent">The container that would take ownership of this node.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node already belongs to a container, including <paramref name="parent" />, or is
    /// <paramref name="parent" /> or one of its ancestors.
    /// </exception>
    /// <remarks>
    /// A container that is asked to hold a node in the slot the node already occupies treats that as no change rather
    /// than calling this method.
    /// </remarks>
    internal void ThrowIfCannotJoin(BencodeNode parent)
    {
        if (Parent is not null)
            throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_NodeAlreadyHasParent);

        for (BencodeNode? ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, this))
                throw new InvalidOperationException(BencodeResourceStrings.Op_Invalid_NodeCycle);
        }
    }

    /// <summary>
    /// Compares two arrays element-wise in order.
    /// </summary>
    /// <param name="left">The first array.</param>
    /// <param name="right">The second array.</param>
    /// <returns><see langword="true" /> when the arrays have equal elements in the same order.</returns>
    private static bool ArrayEquals(BencodeArray left, BencodeArray right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            if (!DeepEquals(left[i], right[i]))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Compares two objects by key set with deeply equal values, independently of key order.
    /// </summary>
    /// <param name="left">The first object.</param>
    /// <param name="right">The second object.</param>
    /// <returns><see langword="true" /> when the objects have the same keys mapped to deeply equal values.</returns>
    private static bool ObjectEquals(BencodeObject left, BencodeObject right)
    {
        if (left.Count != right.Count)
            return false;

        foreach (KeyValuePair<string, BencodeNode?> entry in left)
        {
            if (!right.TryGetValue(entry.Key, out BencodeNode? other) || !DeepEquals(entry.Value, other))
                return false;
        }

        return true;
    }
}
