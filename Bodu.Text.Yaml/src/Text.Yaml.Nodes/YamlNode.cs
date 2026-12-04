// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlNode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml.Nodes;

/// <summary>
/// Represents a node in a mutable YAML document object model, in the manner of
/// <see cref="System.Text.Json.Nodes.JsonNode" />.
/// </summary>
/// <remarks>
/// <para>
/// The node tree is fully mutable: mappings (<see cref="YamlObject" />), sequences (<see cref="YamlArray" />), and
/// scalars (<see cref="YamlValue" />) can be created, edited, and re-serialized.
/// </para>
/// <para>
/// A node may appear at most once in a tree: it belongs to at most one container, and appears in that container once.
/// Adding, inserting, or assigning a node that already belongs to a container, including the container it is being
/// added to, throws an <see cref="InvalidOperationException" />; assigning a node over itself is the one exception.
/// Adding a container to itself or to one of its own descendants, which would make the tree a cycle, throws an
/// <see cref="InvalidOperationException" /> too. Removing or replacing a node, or clearing its container, detaches it,
/// so that it can be added elsewhere.
/// </para>
/// </remarks>
public abstract class YamlNode
{
    /// <summary>
    /// Initializes a new instance of the <see cref="YamlNode" /> class.
    /// </summary>
    private protected YamlNode()
    {
    }

    /// <summary>
    /// Gets or sets the container that holds this node.
    /// </summary>
    /// <value>
    /// The <see cref="YamlObject" /> or <see cref="YamlArray" /> that holds this node, or <see langword="null" /> when
    /// the node is detached or is the root of its tree.
    /// </value>
    internal YamlNode? Parent { get; set; }

    /// <summary>
    /// Gets or sets the child node at the specified sequence index.
    /// </summary>
    /// <param name="index">The zero-based index.</param>
    /// <value>The child node, or <see langword="null" />.</value>
    /// <exception cref="InvalidOperationException">
    /// The node is not a sequence, or the assigned node already belongs to a container or is this node or one of its
    /// ancestors.
    /// </exception>
    public virtual YamlNode? this[int index]
    {
        get => throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);
        set => throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);
    }

    /// <summary>
    /// Gets or sets the child node mapped to the specified key.
    /// </summary>
    /// <param name="key">The mapping key.</param>
    /// <value>The mapped node, or <see langword="null" />.</value>
    /// <exception cref="InvalidOperationException">
    /// The node is not a mapping, or the assigned node already belongs to a container or is this node or one of its
    /// ancestors.
    /// </exception>
    public virtual YamlNode? this[string key]
    {
        get => throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);
        set => throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);
    }

    /// <summary>
    /// Parses YAML text into a mutable node tree.
    /// </summary>
    /// <param name="yaml">The YAML source.</param>
    /// <returns>The root node, or <see langword="null" /> when the document is empty/null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml" /> is <see langword="null" />.</exception>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static YamlNode? Parse(string yaml)
    {
        Bodu.ThrowHelper.ThrowIfNull(yaml);
        using var document = YamlDocument.Parse(yaml);
        return FromElement(document.RootElement);
    }

    /// <summary>
    /// Returns this node as a <see cref="YamlObject" />.
    /// </summary>
    /// <returns>The node typed as a mapping.</returns>
    /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
    public YamlObject AsObject() => this as YamlObject ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

    /// <summary>
    /// Returns this node as a <see cref="YamlArray" />.
    /// </summary>
    /// <returns>The node typed as a sequence.</returns>
    /// <exception cref="InvalidOperationException">The node is not a sequence.</exception>
    public YamlArray AsArray() => this as YamlArray ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

    /// <summary>
    /// Returns this node as a <see cref="YamlValue" />.
    /// </summary>
    /// <returns>The node typed as a scalar.</returns>
    /// <exception cref="InvalidOperationException">The node is not a scalar.</exception>
    public YamlValue AsValue() => this as YamlValue ?? throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

    /// <summary>
    /// Serializes the node tree to YAML text.
    /// </summary>
    /// <returns>The YAML representation of the node.</returns>
    /// <exception cref="ArgumentException">A string or key in the node tree contains an unpaired surrogate.</exception>
    public string ToYamlString()
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8YamlWriter(buffer);
        WriteTo(writer);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Writes this node to the given writer.
    /// </summary>
    /// <param name="writer">The writer to emit into.</param>
    /// <exception cref="ArgumentException">A string or key in the node tree contains an unpaired surrogate.</exception>
    public abstract void WriteTo(Utf8YamlWriter writer);

    /// <summary>
    /// Reads a node from the reader, which must be positioned on the first token of the value to read.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <returns>The node read from the reader, or a null reference for a null scalar.</returns>
    /// <remarks>
    /// On return the reader is positioned on the value's last token (the scalar token itself, or the container's end
    /// token), matching the read-positioning contract the serializer's converters observe. Aliases and merge keys are
    /// already resolved by the reader, so the produced tree is fully composed.
    /// </remarks>
    internal static YamlNode ReadFrom(ref Reader.Utf8YamlReader reader)
    {
        switch (reader.TokenType)
        {
            case YamlTokenType.Null:
                return null!;

            case YamlTokenType.Boolean:
                return YamlValue.Create(reader.GetBoolean());

            case YamlTokenType.Integer:
                return YamlValue.Create(reader.GetInt64());

            case YamlTokenType.Float:
                return YamlValue.Create(reader.GetDouble());

            case YamlTokenType.String:
                return YamlValue.Create(reader.GetString());

            case YamlTokenType.StartSequence:
            {
                var array = new YamlArray(reader.CurrentChildCount);
                while (reader.Read() && reader.TokenType != YamlTokenType.EndSequence)
                    array.Add(ReadFrom(ref reader));

                return array;
            }

            case YamlTokenType.StartMapping:
            {
                var obj = new YamlObject(reader.CurrentChildCount);
                while (reader.Read() && reader.TokenType != YamlTokenType.EndMapping)
                {
                    string name = reader.GetString();
                    reader.Read();
                    obj.AddParsed(name, ReadFrom(ref reader));
                }

                return obj;
            }

            default:
                throw new YamlSerializationException(YamlResourceStrings.Op_Invalid_YamlExpectedScalar);
        }
    }

    /// <summary>
    /// Builds a mutable node from a read-only document element.
    /// </summary>
    /// <param name="element">The element to convert.</param>
    /// <returns>The corresponding mutable node, or <see langword="null" /> for a null scalar.</returns>
    /// <remarks>
    /// The tree is built from the document's rows, decoding each key through a cache that lives for the build, so that
    /// a key the document repeats is held by one string in every mapping that names it.
    /// </remarks>
    internal static YamlNode? FromElement(YamlElement element)
    {
        YamlReaderStore store = element.Document.Store;
        var keys = new KeyStringCache();
        try
        {
            return FromRow(store, element.Index, keys);
        }
        finally
        {
            keys.Release();
        }
    }

    /// <summary>
    /// Builds a mutable node from a row of a parsed store, as the element over the row would be converted.
    /// </summary>
    /// <param name="store">The parsed store.</param>
    /// <param name="index">The row index, which may be an alias row.</param>
    /// <param name="keys">The cache through which the build decodes keys.</param>
    /// <returns>The corresponding mutable node, or <see langword="null" /> for a null scalar.</returns>
    /// <exception cref="InvalidOperationException">The row is not a scalar, a sequence or a mapping.</exception>
    private static YamlNode? FromRow(YamlReaderStore store, int index, KeyStringCache keys)
    {
        ref YamlReaderRow row = ref store[index];
        if (row.Kind == YamlReaderNodeKind.Alias && row.AliasTarget >= 0)
            row = ref store[row.AliasTarget];

        switch (row.Kind)
        {
            case YamlReaderNodeKind.Scalar:
                switch (row.ValueKind)
                {
                    case YamlValueKind.Null:
                        return null;
                    case YamlValueKind.Boolean:
                        return YamlValue.Create(row.AsBoolean());
                    case YamlValueKind.Integer:
                        return YamlValue.Create(row.AsInt64());
                    case YamlValueKind.Float:
                        return YamlValue.Create(row.AsDouble());
                    case YamlValueKind.String:
                        return YamlValue.Create(store.GetString(row.GetText()));
                }

                break;

            case YamlReaderNodeKind.Sequence:
                var array = new YamlArray(row.ChildCount);
                for (int child = row.FirstChild; child >= 0; child = store[child].NextSibling)
                    array.Add(FromRow(store, child, keys));

                return array;

            case YamlReaderNodeKind.Mapping:
                var obj = new YamlObject(row.ChildCount);
                for (int child = row.FirstChild; child >= 0; child = store[child].NextSibling)
                {
                    string key = keys.GetString(store.GetSpan(store[child].GetKey()));
                    obj.AddParsed(key, FromRow(store, child, keys));
                }

                return obj;

            default:
                // An unresolved alias reads as null, as its element's value kind does.
                return null;
        }

        // A scalar of no value kind is read as a mapping, which it is not.
        throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);
    }

    /// <summary>
    /// Enforces the rules a node must meet before a container takes ownership of it: the node belongs to no container
    /// yet, and it is neither the container nor one of the container's ancestors, either of which would make the tree a
    /// cycle.
    /// </summary>
    /// <param name="parent">The container that would take ownership of this node.</param>
    /// <exception cref="InvalidOperationException">
    /// This node already belongs to a container, or is <paramref name="parent" /> or one of its ancestors.
    /// </exception>
    internal void ThrowIfCannotJoin(YamlNode parent)
    {
        if (Parent is not null) throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlNodeAlreadyHasParent);

        for (YamlNode? ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, this))
                throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlNodeCycle);
        }
    }

    /// <summary>
    /// Writes a child node to the writer, emitting a null scalar when the child is absent.
    /// </summary>
    /// <param name="writer">The writer to emit into.</param>
    /// <param name="node">The child node, or <see langword="null" />.</param>
    private protected static void WriteChild(Utf8YamlWriter writer, YamlNode? node)
    {
        if (node is null)
            writer.WriteNull();
        else
            node.WriteTo(writer);
    }
}
