// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Represents a single node in a mutable TOML document object model, serving as the base for the three concrete node
/// kinds - <see cref="TomlObject" />, <see cref="TomlArray" />, and <see cref="TomlValue" />.
/// </summary>
/// <remarks>
/// <para>
/// A node tree is editable in place: containers expose the standard collection surfaces, scalar values can be replaced,
/// and any node can be re-serialized to normalized TOML through <see cref="WriteTo" /> or <see cref="ToUtf8Bytes()" />.
/// TOML defines eight scalar value kinds - a string, a 64-bit integer, a float, a Boolean, and the four date-time
/// kinds - and has no null token, so the model defines no null node; a tree that still contains a
/// <see langword="null" /> entry cannot be written.
/// </para>
/// <para>
/// A TOML document's root is always a table, so a document cannot be a bare scalar or array.
/// <see cref="Parse(ReadOnlySpan{byte})" /> therefore yields a <see cref="TomlObject" /> root, and serializing a node
/// whose root is not a table throws.
/// </para>
/// <para>
/// Each node has at most one parent, and appears in it once. Adding a node that already belongs to a container, the
/// same one included, throws an <see cref="InvalidOperationException" />, as does adding a container to itself or to
/// one of its own descendants, which would make the tree a cycle.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// // Parse a document, edit it in place, add a nested table, then serialize the result.
/// TomlObject config = TomlNode.Parse("name = \"app\"\nport = 8080\n"u8)!.AsObject();
/// config["port"] = 9090;        // replace a scalar
/// config["debug"] = true;       // add a scalar
///
/// var server = new TomlObject();
/// server["host"] = "localhost";
/// config["server"] = server;    // add a nested table
///
/// // Emits the scalar members as key/value lines, then the nested table as a [server] block.
/// string toml = config.ToString();
///]]>
/// </code>
/// </example>
public abstract class TomlNode
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TomlNode" /> class.
    /// </summary>
    /// <remarks>
    /// The constructor is accessible only within this assembly, which closes derivation to the three concrete node
    /// kinds defined alongside it.
    /// </remarks>
    private protected TomlNode()
    {
    }

    /// <summary>
    /// Gets the node that contains this node, or <see langword="null" /> when this node is the root of its tree.
    /// </summary>
    /// <value>The containing node, or <see langword="null" /> for a root node.</value>
    public TomlNode? Parent { get; internal set; }

    /// <summary>
    /// Gets the topmost node of the tree this node belongs to.
    /// </summary>
    /// <value>The root node reached by following <see cref="Parent" /> until it is <see langword="null" />.</value>
    public TomlNode Root
    {
        get
        {
            TomlNode current = this;
            while (current.Parent is { } parent)
                current = parent;

            return current;
        }
    }

    /// <summary>
    /// Gets the comments on the lines above this node.
    /// </summary>
    /// <value>
    /// The comments in order, each the text after its <c>#</c>. The list is empty when there are none, and can be
    /// changed.
    /// </value>
    /// <remarks>
    /// <para>
    /// The text is written after the <c>#</c> as it is, so a comment that should read <c># note</c> is added as
    /// <c>" note"</c>. A line break in it starts another comment line. Text that holds another control character, a tab
    /// excepted, makes the write throw.
    /// </para>
    /// <para>
    /// The comments are written above the member's key, the table's header, or the array element. Those of an array of
    /// tables are written above its first header, before those of its first element, and those of a root table above
    /// the document, with a blank line after them.
    /// </para>
    /// </remarks>
    public IList<string> LeadingComments =>
        EnsureComments().EnsureLeading();

    /// <summary>
    /// Gets or sets the comment at the end of this node's line.
    /// </summary>
    /// <value>The text after the <c>#</c>, or <see langword="null" /> when there is no comment.</value>
    /// <remarks>
    /// The line is that of a value, that of the end of an array, or that of a table's header. An array of tables has no
    /// line of its own, and neither has a root table, so the comment is written on a line after the
    /// <see cref="LeadingComments" />.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when the assigned text contains a line break or another control character other than a tab, or an
    /// unpaired surrogate.
    /// </exception>
    public string? InlineComment
    {
        get => Comments?.Inline;
        set
        {
            if (value is not null)
                Utf8TomlWriter.ThrowIfInvalidInlineComment(value, nameof(value));
            else if (Comments is null)
                return;

            EnsureComments().Inline = value;
        }
    }

    /// <summary>
    /// Gets the comments of this node.
    /// </summary>
    /// <value>The comments, or <see langword="null" /> when the node has never been given or asked for any.</value>
    private protected abstract TomlComments? Comments { get; }

    /// <summary>
    /// Gets or sets the element at the specified index, treating this node as a <see cref="TomlArray" />.
    /// </summary>
    /// <param name="index">The zero-based index of the element.</param>
    /// <value>The element at <paramref name="index" />, which may be <see langword="null" />.</value>
    /// <exception cref="InvalidOperationException">Thrown when this node is not a <see cref="TomlArray" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="index" /> is outside the bounds of the array.
    /// </exception>
    public TomlNode? this[int index]
    {
        get => AsArray()[index];
        set => AsArray()[index] = value;
    }

    /// <summary>
    /// Gets or sets the value associated with the specified property name, treating this node as a
    /// <see cref="TomlObject" />.
    /// </summary>
    /// <param name="propertyName">The property name to look up.</param>
    /// <value>The value associated with <paramref name="propertyName" />, which may be <see langword="null" />.</value>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="TomlObject" />.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="propertyName" /> is <see langword="null" />.
    /// </exception>
    public TomlNode? this[string propertyName]
    {
        get => AsObject()[propertyName];
        set => AsObject()[propertyName] = value;
    }

    /// <summary>
    /// Returns this node as a <see cref="TomlObject" />.
    /// </summary>
    /// <returns>This node cast to <see cref="TomlObject" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="TomlObject" />.
    /// </exception>
    public TomlObject AsObject() =>
        this as TomlObject
            ?? throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_NodeNotObject, GetValueKind()));

    /// <summary>
    /// Returns this node as a <see cref="TomlArray" />.
    /// </summary>
    /// <returns>This node cast to <see cref="TomlArray" />.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this node is not a <see cref="TomlArray" />.</exception>
    public TomlArray AsArray() =>
        this as TomlArray
            ?? throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_NodeNotArray, GetValueKind()));

    /// <summary>
    /// Returns this node as a <see cref="TomlValue" />.
    /// </summary>
    /// <returns>This node cast to <see cref="TomlValue" />.</returns>
    /// <exception cref="InvalidOperationException">Thrown when this node is not a <see cref="TomlValue" />.</exception>
    public TomlValue AsValue() =>
        this as TomlValue
            ?? throw new InvalidOperationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_NodeNotValue, GetValueKind()));

    /// <summary>
    /// Gets the kind of value this node represents.
    /// </summary>
    /// <returns>The <see cref="TomlValueKind" /> of this node.</returns>
    public abstract TomlValueKind GetValueKind();

    /// <summary>
    /// Returns the scalar value of this node converted to the requested type, treating this node as a
    /// <see cref="TomlValue" />.
    /// </summary>
    /// <typeparam name="T">The type to convert the scalar value to.</typeparam>
    /// <returns>The converted scalar value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when this node is not a <see cref="TomlValue" />, or its stored value cannot be converted to
    /// <typeparamref name="T" />.
    /// </exception>
    public T GetValue<T>() =>
        AsValue().GetValue<T>();

    /// <summary>
    /// Writes the normalized TOML encoding of this node to the supplied writer.
    /// </summary>
    /// <param name="writer">The destination writer.</param>
    /// <exception cref="ArgumentException">
    /// Thrown when a string or key in the subtree rooted at this node contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="TomlSerializationException">
    /// Thrown when the subtree rooted at this node contains a <see langword="null" /> entry, which has no TOML
    /// representation.
    /// </exception>
    /// <remarks>
    /// Because a TOML document's root must be a table, the writer produces a document only when the outermost node is a
    /// <see cref="TomlObject" />. Writing a node whose root is a scalar or array yields no document; use
    /// <see cref="ToUtf8Bytes()" /> to obtain the normalized bytes, which validates the table-root rule.
    /// </remarks>
    public abstract void WriteTo(Utf8TomlWriter writer);

    /// <summary>
    /// Serializes this node to a new normalized TOML byte array.
    /// </summary>
    /// <returns>The UTF-8 TOML encoding of this node.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when a string or key in the subtree rooted at this node contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="TomlSerializationException">
    /// Thrown when this node's root is not a <see cref="TomlObject" />, or the subtree rooted at this node contains a
    /// <see langword="null" /> entry, which has no TOML representation.
    /// </exception>
    public byte[] ToUtf8Bytes() =>
        ToUtf8Bytes(default);

    /// <summary>
    /// Serializes this node to a new TOML byte array, using the supplied writer options.
    /// </summary>
    /// <param name="options">The options, which select the layout and the maximum nesting depth.</param>
    /// <returns>The UTF-8 TOML encoding of this node.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when a string or key in the subtree rooted at this node contains an unpaired surrogate.
    /// </exception>
    /// <exception cref="TomlSerializationException">
    /// Thrown when this node's root is not a <see cref="TomlObject" />, the subtree rooted at this node contains a
    /// <see langword="null" /> entry, which has no TOML representation, or it is nested deeper than
    /// <paramref name="options" /> allows.
    /// </exception>
    public byte[] ToUtf8Bytes(TomlWriterOptions options)
    {
        if (GetValueKind() != TomlValueKind.Table)
        {
            throw new TomlSerializationException(
                string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_RootNotTable, GetType()));
        }

        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8TomlWriter(buffer, options);
        try
        {
            WriteTo(writer);
            return buffer.WrittenSpan.ToArray();
        }
        finally
        {
            // Nothing else holds the writer, so the next writer on the thread can have its state.
            writer.EndSerialization();
        }
    }

    /// <summary>
    /// Parses a single TOML document into a node tree.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <returns>The root node of the parsed tree, which is always a <see cref="TomlObject" />.</returns>
    /// <exception cref="TomlFormatException">
    /// Thrown when <paramref name="utf8Toml" /> is not a valid TOML document.
    /// </exception>
    public static TomlNode? Parse(ReadOnlySpan<byte> utf8Toml) =>
        Parse(utf8Toml, default);

    /// <summary>
    /// Parses a single TOML document into a node tree, using the supplied options for the parse and for every table it
    /// creates.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <param name="options">
    /// The options, which select the TOML version to parse, whether property names ignore case, and whether comments
    /// are kept.
    /// </param>
    /// <returns>The root node of the parsed tree, which is always a <see cref="TomlObject" />.</returns>
    /// <exception cref="TomlFormatException">
    /// Thrown when <paramref name="utf8Toml" /> is not a valid document of the TOML version
    /// <see cref="TomlNodeOptions.SpecVersion" /> selects, or when <paramref name="options" /> selects case-insensitive
    /// lookups and a table holds two keys that differ only in case.
    /// </exception>
    /// <remarks>
    /// Every <see cref="TomlObject" /> materialized while parsing adopts the comparison selected by
    /// <paramref name="options" />, so a case-insensitive parse yields a tree whose table lookups ignore case. Such a
    /// tree cannot hold two keys of one table that differ only in case, which TOML allows, so the parse throws where
    /// the second of them starts rather than keep only one of their values. Comments are dropped unless
    /// <see cref="TomlNodeOptions.PreserveComments" /> is set.
    /// </remarks>
    public static TomlNode? Parse(ReadOnlySpan<byte> utf8Toml, TomlNodeOptions options)
    {
        // A case-insensitive parse records where each key starts, so a collision is reported at the second key. The
        // reader walks the parse's pooled buffers in place, and the tree it builds holds none of them, so they go back
        // to the pools when the tree is built, or when building it fails.
        var readerOptions = new TomlReaderOptions { SpecVersion = options.SpecVersion };
        var reader = new TomlDocumentReader(utf8Toml, readerOptions, recordKeyOffsets: options.PropertyNameCaseInsensitive, pooled: true, recordComments: options.PreserveComments);
        TomlNode?[]? nodes = null;
        try
        {
            if (!reader.Read())
                throw new TomlFormatException(TomlResourceStrings.Format_Invalid_TomlExpectedValue);

            if (reader.Comments is not { Count: > 0 } comments)
                return Materialize(ref reader, reader.CurrentRowIndex, options, nodes: null);

            // A comment names the row it belongs to, so the node built from each such row is kept until it has them.
            nodes = ArrayPool<TomlNode?>.Shared.Rent(reader.Rows.Length);
            TomlNode root = Materialize(ref reader, reader.CurrentRowIndex, options, nodes);
            nodes[reader.CurrentRowIndex] = root;
            AddComments(ref reader, nodes, comments);
            return root;
        }
        finally
        {
            // The pool must not keep the tree alive.
            if (nodes is not null)
            {
                nodes[reader.CurrentRowIndex] = null;
                foreach (TomlCommentSpan comment in reader.Comments!)
                    nodes[comment.Row] = null;

                ArrayPool<TomlNode?>.Shared.Return(nodes);
            }

            reader.Release();
        }
    }

    /// <summary>
    /// Reads a node from the reader, which must be positioned on the first token of the value to read.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <returns>The node read from the reader.</returns>
    /// <exception cref="TomlSerializationException">
    /// Thrown when the reader is positioned on an unexpected token.
    /// </exception>
    /// <remarks>
    /// On return the reader is positioned on the value's last token (the scalar token itself, or the container's end
    /// token), matching the read-positioning contract the serializer's converters observe. Tables are created with the
    /// default, case-sensitive comparison.
    /// </remarks>
    internal static TomlNode ReadFrom(ref TomlDocumentReader reader) =>
        ReadFrom(ref reader, default);

    /// <summary>
    /// Reads a node from the reader, which must be positioned on the first token of the value to read, materializing
    /// every table with the comparison selected by the supplied options.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <returns>The node read from the reader.</returns>
    /// <exception cref="TomlSerializationException">
    /// Thrown when the reader is positioned on an unexpected token.
    /// </exception>
    /// <remarks>
    /// On return the reader is positioned on the value's last token (the scalar token itself, or the container's end
    /// token), matching the read-positioning contract the serializer's converters observe.
    /// </remarks>
    internal static TomlNode ReadFrom(ref TomlDocumentReader reader, TomlNodeOptions options)
    {
        switch (reader.TokenType)
        {
            case TomlTokenType.String:
                return TomlValue.Create(reader.GetString());

            case TomlTokenType.Integer:
                return TomlValue.Create(reader.GetInt64());

            case TomlTokenType.Float:
                return TomlValue.Create(reader.GetDouble());

            case TomlTokenType.Boolean:
                return TomlValue.Create(reader.GetBoolean());

            case TomlTokenType.OffsetDateTime:
                return TomlValue.Create(reader.GetDateTimeOffset());

            case TomlTokenType.LocalDateTime:
                return TomlValue.Create(reader.GetDateTime());

            case TomlTokenType.LocalDate:
                return TomlValue.Create(reader.GetDateOnly());

            case TomlTokenType.LocalTime:
                return TomlValue.Create(reader.GetTimeOnly());

            case TomlTokenType.StartArray:
            {
                // The reader knows how many elements the array has, so the array reserves their room before it reads them.
                var array = new TomlArray();
                array.EnsureCapacity(reader.ChildCount);
                while (reader.Read() && reader.TokenType != TomlTokenType.EndArray)
                    array.Add(ReadFrom(ref reader, options));

                return array;
            }

            case TomlTokenType.StartTable:
            {
                // The reader knows how many members the table has, so the table reserves their room before it reads them.
                var obj = new TomlObject(options, reader.ChildCount);
                while (reader.Read() && reader.TokenType != TomlTokenType.EndTable)
                {
                    // The reader rejects a repeated key, so a key the table already holds differs from the earlier one
                    // only in case: keeping either value would silently lose the other.
                    string key = reader.GetString();
                    if (options.PropertyNameCaseInsensitive && obj.ContainsKey(key))
                    {
                        throw reader.CreateFormatException(
                            string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Format_Invalid_TomlKeyCaseCollision, key));
                    }

                    reader.Read();
                    obj.AddParsed(key, ReadFrom(ref reader, options));
                }

                return obj;
            }

            default:
                throw new TomlSerializationException(
                    string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_ExpectedValue, reader.TokenType));
        }
    }

    /// <summary>
    /// Builds the node of a row of a parsed document's store, and the nodes of everything beneath it, reading the rows
    /// directly rather than through the reader's token stream.
    /// </summary>
    /// <param name="reader">The reader over the store, which the method does not move.</param>
    /// <param name="row">The index of the row of the value to build.</param>
    /// <param name="options">The node options controlling property-name case sensitivity.</param>
    /// <param name="nodes">
    /// The array that receives the node built from each row beneath the row that a comment belongs to, at the row's
    /// index, or <see langword="null" /> when the build recorded no comments.
    /// </param>
    /// <returns>The node built for the row.</returns>
    /// <exception cref="TomlFormatException">
    /// Thrown when <paramref name="options" /> selects case-insensitive lookups and a table holds two keys that differ
    /// only in case.
    /// </exception>
    /// <remarks>
    /// The tree is the one <see cref="ReadFrom(ref TomlDocumentReader, TomlNodeOptions)" /> builds from the same rows
    /// through the token stream, which visits the rows in the same order: each table and array is created with room for
    /// its children, which are read and added in order, each key decoded before its value is built, and a key that
    /// collides with an earlier one ignoring case is reported where it starts, as the stream's property name reports
    /// it.
    /// </remarks>
    private static TomlNode Materialize(ref TomlDocumentReader reader, int row, TomlNodeOptions options, TomlNode?[]? nodes)
    {
        TomlReaderRow[] rows = reader.Rows;
        switch (rows[row].Kind)
        {
            case TomlReaderNodeKind.Table:
            {
                var obj = new TomlObject(options, rows[row].ChildCount);
                for (int child = rows[row].FirstChild; child >= 0; child = rows[child].NextSibling)
                {
                    // The parse rejects a repeated key, so a key the table already holds differs from the earlier one
                    // only in case: keeping either value would silently lose the other.
                    string key = reader.GetKeyString(child);
                    if (options.PropertyNameCaseInsensitive && obj.ContainsKey(key))
                    {
                        throw reader.CreatePropertyNameFormatException(
                            child,
                            string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Format_Invalid_TomlKeyCaseCollision, key));
                    }

                    TomlNode value = Materialize(ref reader, child, options, nodes);
                    if ((rows[child].Flags & TomlReaderRowFlags.Commented) != 0)
                        nodes![child] = value;

                    obj.AddParsed(key, value);
                }

                return obj;
            }

            case TomlReaderNodeKind.Array:
            {
                var array = new TomlArray();
                array.EnsureCapacity(rows[row].ChildCount);
                for (int child = rows[row].FirstChild; child >= 0; child = rows[child].NextSibling)
                {
                    TomlNode element = Materialize(ref reader, child, options, nodes);
                    if ((rows[child].Flags & TomlReaderRowFlags.Commented) != 0)
                        nodes![child] = element;

                    array.AddParsed(element);
                }

                return array;
            }

            default:
                return rows[row].TokenType switch
                {
                    TomlTokenType.String => TomlValue.Create(reader.GetStringOfRow(row)),
                    TomlTokenType.Integer => TomlValue.Create(rows[row].AsInt64()),
                    TomlTokenType.Float => TomlValue.Create(rows[row].AsDouble()),
                    TomlTokenType.Boolean => TomlValue.Create(rows[row].AsBoolean()),
                    TomlTokenType.OffsetDateTime => TomlValue.Create(rows[row].AsDateTimeOffset()),
                    TomlTokenType.LocalDateTime => TomlValue.Create(rows[row].AsDateTime()),
                    TomlTokenType.LocalDate => TomlValue.Create(rows[row].AsDateOnly()),
                    TomlTokenType.LocalTime => TomlValue.Create(rows[row].AsTimeOnly()),
                    _ => throw new TomlSerializationException(
                        string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_ExpectedValue, rows[row].TokenType)),
                };
        }
    }

    /// <summary>
    /// Gives the nodes of a parsed document's tree the comments that belong to them.
    /// </summary>
    /// <param name="reader">The reader over the document's store.</param>
    /// <param name="nodes">
    /// The node built from each row of the store that a comment belongs to, at the row's index.
    /// </param>
    /// <param name="comments">The comments, in source order.</param>
    private static void AddComments(ref TomlDocumentReader reader, TomlNode?[] nodes, List<TomlCommentSpan> comments)
    {
        foreach (TomlCommentSpan comment in comments)
        {
            TomlComments target = nodes[comment.Row]!.EnsureComments();
            string text = reader.GetCommentText(comment);
            switch (comment.Place)
            {
                case TomlCommentPlace.Leading:
                    target.EnsureLeading().Add(text);
                    break;

                case TomlCommentPlace.Inline:
                    target.Inline = text;
                    break;

                default:
                    target.EnsureTrailing().Add(text);
                    break;
            }
        }
    }

    /// <summary>
    /// Creates a deep copy of this node and its entire subtree, comments included.
    /// </summary>
    /// <returns>An independent clone with no parent.</returns>
    public abstract TomlNode DeepClone();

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
    /// Scalars compare by kind and value. Arrays compare element-wise in order, and tables compare by key set with
    /// equal values, independently of in-memory key order. Comments are not compared.
    /// </remarks>
    public static bool DeepEquals(TomlNode? node1, TomlNode? node2)
    {
        if (ReferenceEquals(node1, node2))
            return true;
        if (node1 is null || node2 is null)
            return false;

        TomlValueKind kind = node1.GetValueKind();
        if (kind != node2.GetValueKind())
            return false;

        return kind switch
        {
            TomlValueKind.Array => ArrayEquals(node1.AsArray(), node2.AsArray()),
            TomlValueKind.Table => ObjectEquals(node1.AsObject(), node2.AsObject()),
            _ => node1.AsValue().ValueEquals(node2.AsValue()),
        };
    }

    /// <summary>
    /// Returns a string representation of this node.
    /// </summary>
    /// <returns>A textual rendering of this node.</returns>
    /// <remarks>
    /// A <see cref="TomlObject" /> renders as the document <see cref="ToUtf8Bytes()" /> writes for it. A
    /// <see cref="TomlArray" />, which cannot be a document's root, renders as the inline array a document writes for
    /// it after a member's key, such as <c>[1, "two", { a = 3 }]</c>. A <see cref="TomlValue" /> renders as the text of
    /// its value, and never throws.
    /// <para>
    /// The comments inside a table or array are rendered with it, as are those of a table itself. Those around an array
    /// or a value are written by whatever holds it.
    /// </para>
    /// <para>
    /// A table or array is rendered by writing it as TOML, so its <see cref="ToString" /> throws, as
    /// <see cref="ToUtf8Bytes()" /> does, when the subtree rooted at it holds a <see langword="null" /> entry, which
    /// has no TOML representation, or a string or key with an unpaired surrogate, which has no UTF-8 encoding.
    /// </para>
    /// </remarks>
    public abstract override string ToString();

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied string.
    /// </summary>
    /// <param name="value">The string to wrap.</param>
    public static implicit operator TomlNode(string value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied 64-bit integer.
    /// </summary>
    /// <param name="value">The integer to wrap.</param>
    public static implicit operator TomlNode(long value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied 32-bit integer.
    /// </summary>
    /// <param name="value">The integer to wrap.</param>
    public static implicit operator TomlNode(int value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied floating-point value.
    /// </summary>
    /// <param name="value">The floating-point value to wrap.</param>
    public static implicit operator TomlNode(double value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied Boolean value.
    /// </summary>
    /// <param name="value">The Boolean value to wrap.</param>
    public static implicit operator TomlNode(bool value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied offset date-time value.
    /// </summary>
    /// <param name="value">The offset date-time value to wrap.</param>
    public static implicit operator TomlNode(DateTimeOffset value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied local date-time value.
    /// </summary>
    /// <param name="value">The local date-time value to wrap.</param>
    public static implicit operator TomlNode(DateTime value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied local date value.
    /// </summary>
    /// <param name="value">The local date value to wrap.</param>
    public static implicit operator TomlNode(DateOnly value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Creates a <see cref="TomlValue" /> that wraps the supplied local time value.
    /// </summary>
    /// <param name="value">The local time value to wrap.</param>
    public static implicit operator TomlNode(TimeOnly value) =>
        TomlValue.Create(value);

    /// <summary>
    /// Reads the scalar value of the supplied node as a string.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a string-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator string(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<string>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a 64-bit integer.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not an integer-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator long(TomlNode node)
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
    /// Thrown when <paramref name="node" /> is not an integer-valued <see cref="TomlValue" /> whose value fits a 32-bit
    /// integer.
    /// </exception>
    public static explicit operator int(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<int>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a floating-point value.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a float-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator double(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<double>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a Boolean.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a Boolean-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator bool(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<bool>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as an offset date-time.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not an offset-date-time-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator DateTimeOffset(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<DateTimeOffset>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a local date-time.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a local-date-time-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator DateTime(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<DateTime>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a local date.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a local-date-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator DateOnly(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<DateOnly>();
    }

    /// <summary>
    /// Reads the scalar value of the supplied node as a local time.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="node" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <paramref name="node" /> is not a local-time-valued <see cref="TomlValue" />.
    /// </exception>
    public static explicit operator TimeOnly(TomlNode node)
    {
        ThrowHelper.ThrowIfNull(node);
        return node.GetValue<TimeOnly>();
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
    internal void AssignParent(TomlNode parent)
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
    internal void ThrowIfCannotJoin(TomlNode parent)
    {
        if (Parent is not null)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_NodeAlreadyHasParent);

        for (TomlNode? ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, this))
                throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_NodeCycle);
        }
    }

    /// <summary>
    /// Takes over the comments around a node this one replaces, unless it has comments around it of its own.
    /// </summary>
    /// <param name="replaced">The node replaced, or <see langword="null" />.</param>
    /// <remarks>
    /// A comment above a key or at the end of its line usually describes the setting, which a new value leaves as it
    /// is. The comments at the end of a table or array belong to what it holds, so they go with it.
    /// </remarks>
    internal void InheritComments(TomlNode? replaced)
    {
        if (replaced?.Comments is { IsAround: true } source && Comments is not { IsAround: true })
            EnsureComments().CopyAround(source);
    }

    /// <summary>
    /// Gets the comments of this node, giving it an object to hold them if it has none.
    /// </summary>
    /// <returns>The comments, which are the same object for every thread that asks at once.</returns>
    private protected abstract TomlComments EnsureComments();

    /// <summary>
    /// Compares two arrays element-wise in order.
    /// </summary>
    /// <param name="left">The first array.</param>
    /// <param name="right">The second array.</param>
    /// <returns><see langword="true" /> when the arrays have equal elements in the same order.</returns>
    private static bool ArrayEquals(TomlArray left, TomlArray right)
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
    /// Compares two tables by key set with deeply equal values, independently of key order.
    /// </summary>
    /// <param name="left">The first table.</param>
    /// <param name="right">The second table.</param>
    /// <returns><see langword="true" /> when the tables have the same keys mapped to deeply equal values.</returns>
    private static bool ObjectEquals(TomlObject left, TomlObject right)
    {
        if (left.Count != right.Count)
            return false;

        foreach (KeyValuePair<string, TomlNode?> entry in left)
        {
            if (!right.TryGetValue(entry.Key, out TomlNode? other) || !DeepEquals(entry.Value, other))
                return false;
        }

        return true;
    }
}
