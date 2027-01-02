// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocument.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Unicode;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml.Document;

/// <summary>
/// Represents a parsed, read-only YAML document as an immutable tree of <see cref="YamlElement" /> views over a flat,
/// index-linked node store, in the manner of <see cref="System.Text.Json.JsonDocument" />.
/// </summary>
/// <remarks>
/// <para>
/// The document materializes a single YAML document from its source. Element views are lightweight structs that remain
/// valid until the document is disposed. The type is not thread-safe for concurrent disposal with reads.
/// </para>
/// <para>
/// A parsed document holds its node store, a copy of its source and the text decoded from it in buffers rented from the
/// shared pools, and returns them when it is disposed, as <see cref="System.Text.Json.JsonDocument" /> does; a document
/// that is never disposed leaves them to the garbage collector. A scalar's text is decoded when it is read.
/// </para>
/// </remarks>
public sealed partial class YamlDocument
    : IDisposable
{
    /// <summary>The row index this document's root element views; zero for a parsed document, a subtree row for a document produced by <see cref="ParseValue" />.</summary>
    private readonly int _root;

    /// <summary>Indicates whether the document owns its store and releases it when disposed, rather than viewing a store another owner holds.</summary>
    private readonly bool _ownsStore;

    /// <summary>The store holding the rows, with the root at index zero, and the text they refer to; <see langword="null" /> once the document is disposed.</summary>
    private YamlReaderStore? _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlDocument" /> class over a parsed store.
    /// </summary>
    /// <param name="store">The store holding the rows, with the document root at index zero.</param>
    /// <param name="ownsStore">Whether the document releases the store when it is disposed.</param>
    /// <param name="root">The row index this document's root element views.</param>
    private YamlDocument(YamlReaderStore store, bool ownsStore, int root = 0)
    {
        _store = store;
        _ownsStore = ownsStore;
        _root = root;
    }

    /// <summary>
    /// Gets the root element of the document.
    /// </summary>
    /// <value>The element view onto the document root.</value>
    public YamlElement RootElement => new(this, _root);

    /// <summary>
    /// Creates a document view over the value at the reader's current position and advances the reader past it.
    /// </summary>
    /// <param name="reader">The reader positioned on the value's first token.</param>
    /// <returns>A document whose root element views the value's subtree.</returns>
    /// <remarks>
    /// The document shares the reader's store rather than copying the subtree, and marks the store shared, so that the
    /// store's owner never releases it: the document holds no pooled resources of its own and never requires disposal;
    /// it is reclaimed by garbage collection together with its elements and the store. On return the reader is
    /// positioned on the value's last token (the scalar itself, or the container's end token), matching the
    /// read-positioning contract the serializer's converters observe.
    /// </remarks>
    internal static YamlDocument ParseValue(ref Utf8YamlReader reader)
    {
        YamlReaderStore store = reader.Store;
        store.MarkShared();
        var document = new YamlDocument(store, ownsStore: false, reader.CurrentRow);
        reader.Skip();

        return document;
    }

    /// <summary>
    /// Parses a YAML document from UTF-8 source.
    /// </summary>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML source.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static YamlDocument Parse(ReadOnlySpan<byte> utf8Yaml) =>
        Parse(utf8Yaml, default);

    /// <summary>
    /// Parses a YAML document from UTF-8 source using the specified options.
    /// </summary>
    /// <param name="utf8Yaml">The UTF-8 encoded YAML source.</param>
    /// <param name="options">The parsing options.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static YamlDocument Parse(ReadOnlySpan<byte> utf8Yaml, YamlDocumentOptions options)
    {
        var store = new YamlReaderStore(pooled: true);
        store.CopySource(utf8Yaml);
        return ParsePooled(store, options);
    }

    /// <summary>
    /// Parses a YAML document from a string.
    /// </summary>
    /// <param name="yaml">The YAML source text.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml" /> is <see langword="null" />.</exception>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static YamlDocument Parse(string yaml) =>
        Parse(yaml, default);

    /// <summary>
    /// Parses a YAML document from a string using the specified options.
    /// </summary>
    /// <param name="yaml">The YAML source text.</param>
    /// <param name="options">The parsing options.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml" /> is <see langword="null" />.</exception>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    public static YamlDocument Parse(string yaml, YamlDocumentOptions options)
    {
        Bodu.ThrowHelper.ThrowIfNull(yaml);

        // The text is encoded straight into a rented buffer the parse owns, so it is not copied a second time.
        var store = new YamlReaderStore(pooled: true);
        store.EncodeSource(yaml);
        return ParsePooled(store, options);
    }

    /// <summary>
    /// Parses a YAML document from the source a pooled store holds, releasing the store when the parse fails.
    /// </summary>
    /// <param name="store">The pooled store holding the source, owned by the document from here on.</param>
    /// <param name="options">The parsing options.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="YamlFormatException">The source is not valid YAML.</exception>
    private static YamlDocument ParsePooled(YamlReaderStore store, YamlDocumentOptions options)
    {
        try
        {
            YamlParser.ParseDocument(store, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);
        }
        catch
        {
            store.Release();
            throw;
        }

        return new YamlDocument(store, ownsStore: true);
    }

    /// <summary>
    /// Releases the resources held by the document and invalidates its element views.
    /// </summary>
    /// <remarks>
    /// A document that owns its store returns the store's rented buffers to the shared pools; disposing a document
    /// again, or a document that views another owner's store, releases nothing more.
    /// </remarks>
    public void Dispose()
    {
        YamlReaderStore? store = Interlocked.Exchange(ref _store, null);
        if (store is not null && _ownsStore)
            store.Release();
    }

    /// <summary>
    /// Resolves an alias row to its target, or returns the index unchanged for non-alias rows.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The resolved row index.</returns>
    internal int Resolve(int index)
    {
        ref readonly YamlReaderRow r = ref RowAt(Store, index);
        return r.Kind == YamlReaderNodeKind.Alias && r.AliasTarget >= 0 ? r.AliasTarget : index;
    }

    /// <summary>
    /// Gets the value kind of the node at the specified row.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The value kind.</returns>
    internal YamlValueKind GetKind(int index)
    {
        ref readonly YamlReaderRow r = ref ResolvedRowAt(Store, index);
        return r.Kind switch
        {
            YamlReaderNodeKind.Sequence => YamlValueKind.Sequence,
            YamlReaderNodeKind.Mapping => YamlValueKind.Mapping,
            YamlReaderNodeKind.Scalar => r.ValueKind,
            _ => YamlValueKind.Null,
        };
    }

    /// <summary>
    /// Gets the presentation style of a scalar node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The scalar style.</returns>
    internal YamlScalarStyle GetStyle(int index) => ResolvedRowAt(Store, index).ScalarStyle;

    /// <summary>
    /// Gets the string value of a string scalar node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The string value, decoded from the scalar's text by each call.</returns>
    /// <exception cref="InvalidOperationException">The node is not a string scalar.</exception>
    internal string GetString(int index)
    {
        YamlReaderStore store = Store;
        ref readonly YamlReaderRow r = ref ResolvedRowAt(store, index);
        if (r.Kind != YamlReaderNodeKind.Scalar || r.ValueKind != YamlValueKind.String)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

        return store.GetString(r.GetText());
    }

    /// <summary>
    /// Gets the UTF-8 bytes of the string value of a string scalar node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>
    /// The bytes <see cref="GetString" /> decodes, which are the document's own, valid until it is disposed.
    /// </returns>
    /// <exception cref="InvalidOperationException">The node is not a string scalar.</exception>
    internal ReadOnlySpan<byte> GetStringUtf8(int index)
    {
        YamlReaderStore store = Store;
        ref readonly YamlReaderRow r = ref ResolvedRowAt(store, index);
        if (r.Kind != YamlReaderNodeKind.Scalar || r.ValueKind != YamlValueKind.String)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

        return store.GetSpan(r.GetText());
    }

    /// <summary>
    /// Gets the integer value of an integer scalar node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The integer value.</returns>
    /// <exception cref="InvalidOperationException">The node is not an integer scalar.</exception>
    internal long GetInt64(int index)
    {
        ref readonly YamlReaderRow r = ref ResolvedRowAt(Store, index);
        if (r.ValueKind != YamlValueKind.Integer)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

        return r.AsInt64();
    }

    /// <summary>
    /// Gets the floating-point value of a numeric scalar node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The floating-point value.</returns>
    /// <exception cref="InvalidOperationException">The node is not a numeric scalar.</exception>
    internal double GetDouble(int index)
    {
        ref readonly YamlReaderRow r = ref ResolvedRowAt(Store, index);
        return r.ValueKind switch
        {
            YamlValueKind.Float => r.AsDouble(),
            YamlValueKind.Integer => r.AsInt64(),
            _ => throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind),
        };
    }

    /// <summary>
    /// Gets the boolean value of a boolean scalar node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The boolean value.</returns>
    /// <exception cref="InvalidOperationException">The node is not a boolean scalar.</exception>
    internal bool GetBoolean(int index)
    {
        ref readonly YamlReaderRow r = ref ResolvedRowAt(Store, index);
        if (r.ValueKind != YamlValueKind.Boolean)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

        return r.AsBoolean();
    }

    /// <summary>
    /// Gets the number of elements in a sequence node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The element count.</returns>
    /// <exception cref="InvalidOperationException">The node is not a sequence.</exception>
    internal int GetSequenceLength(int index)
    {
        ref readonly YamlReaderRow r = ref ResolvedRowAt(Store, index);
        if (r.Kind != YamlReaderNodeKind.Sequence)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

        return r.ChildCount;
    }

    /// <summary>
    /// Gets the row index of the first child of a container node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The first child row index, or <c>-1</c> when empty.</returns>
    internal int FirstChild(int index) => ResolvedRowAt(Store, index).FirstChild;

    /// <summary>
    /// Gets the row index of the next sibling of a node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The next sibling row index, or <c>-1</c> when last.</returns>
    internal int NextSibling(int index) => RowAt(Store, index).NextSibling;

    /// <summary>
    /// Gets the number of key/value pairs in a mapping node.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The pair count.</returns>
    /// <exception cref="InvalidOperationException">The node is not a mapping.</exception>
    internal int GetMappingCount(int index)
    {
        ref readonly YamlReaderRow r = ref ResolvedRowAt(Store, index);
        if (r.Kind != YamlReaderNodeKind.Mapping)
            throw new InvalidOperationException(YamlResourceStrings.Op_Invalid_YamlValueKind);

        return r.ChildCount;
    }

    /// <summary>
    /// Gets the decoded key of a mapping value row.
    /// </summary>
    /// <param name="index">The row index of a mapping value.</param>
    /// <returns>The key text, decoded by each call, or the empty string when none.</returns>
    internal string GetKey(int index)
    {
        YamlReaderStore store = Store;
        return store.GetString(RowAt(store, index).GetKey());
    }

    /// <summary>
    /// Gets the UTF-8 bytes of the key of a mapping value row.
    /// </summary>
    /// <param name="index">The row index of a mapping value.</param>
    /// <returns>
    /// The bytes <see cref="GetKey" /> decodes, which are the document's own, valid until it is disposed.
    /// </returns>
    internal ReadOnlySpan<byte> GetKeyUtf8(int index)
    {
        YamlReaderStore store = Store;
        return store.GetSpan(RowAt(store, index).GetKey());
    }

    /// <summary>
    /// Gets the row index of a sequence element by position.
    /// </summary>
    /// <param name="index">The sequence row index.</param>
    /// <param name="elementIndex">The zero-based element position.</param>
    /// <returns>The element row index.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="elementIndex" /> is out of range.</exception>
    internal int GetSequenceElement(int index, int elementIndex)
    {
        // Report the public element indexer's parameter name, which is the caller-facing contract for this guard.
        if (elementIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(index));

        int child = FirstChild(index);
        int i = 0;
        while (child >= 0)
        {
            if (i == elementIndex)
                return child;

            child = NextSibling(child);
            i++;
        }

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    /// <summary>
    /// Attempts to find a mapping value by key.
    /// </summary>
    /// <param name="index">The mapping row index.</param>
    /// <param name="name">The key to find.</param>
    /// <param name="valueRow">When the method returns <see langword="true" />, the value row index.</param>
    /// <returns><see langword="true" /> when the key is present; otherwise <see langword="false" />.</returns>
    /// <remarks>
    /// The name is encoded as UTF-8 once and compared with each key's bytes, which are valid UTF-8, so a key matches
    /// exactly when it equals the name as a string. A name holding an unpaired surrogate equals no key, since every key
    /// decodes from valid UTF-8.
    /// </remarks>
    internal bool TryGetProperty(int index, string name, out int valueRow)
    {
        YamlReaderStore store = Store;
        int child = FirstChild(index);
        valueRow = -1;
        if (child < 0)
            return false;

        int maxLength = Encoding.UTF8.GetMaxByteCount(name.Length);
        byte[]? rented = null;
        Span<byte> buffer = maxLength <= 256 ? stackalloc byte[256] : (rented = ArrayPool<byte>.Shared.Rent(maxLength));
        try
        {
            if (Utf8.FromUtf16(name, buffer, out _, out int written, replaceInvalidSequences: false) != OperationStatus.Done)
                return false;

            ReadOnlySpan<byte> utf8 = buffer[..written];
            while (child >= 0)
            {
                ref readonly YamlReaderRow r = ref RowAt(store, child);
                if (r.KeyLength == utf8.Length && store.GetSpan(r.GetKey()).SequenceEqual(utf8))
                {
                    valueRow = child;
                    return true;
                }

                child = r.NextSibling;
            }

            return false;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>
    /// Gets the store backing the document, throwing when the document has been disposed.
    /// </summary>
    /// <value>The store.</value>
    /// <exception cref="ObjectDisposedException">The document has been disposed.</exception>
    internal YamlReaderStore Store =>
        _store ?? throw new ObjectDisposedException(nameof(YamlDocument));

    /// <summary>
    /// Gets a read-only reference to the row at the specified index, so that reading one field does not copy the whole
    /// row out of the store.
    /// </summary>
    /// <param name="store">The document's store.</param>
    /// <param name="index">The row index.</param>
    /// <returns>A reference to the row in the store.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index" /> is outside the store, as the list the rows were once held in reported it.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref readonly YamlReaderRow RowAt(YamlReaderStore store, int index)
    {
        if ((uint)index >= (uint)store.RowCount)
            YamlParser.ThrowRowIndexOutOfRange(index);

        return ref store.Rows[index];
    }

    /// <summary>
    /// Gets a read-only reference to the row at the specified index, or, when that row is an alias, to the row it
    /// resolves to, as <see cref="Resolve" /> resolves it.
    /// </summary>
    /// <param name="store">The document's store.</param>
    /// <param name="index">The row index.</param>
    /// <returns>A reference to the resolved row in the store.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index" /> is outside the store, as the list the rows were once held in reported it.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref readonly YamlReaderRow ResolvedRowAt(YamlReaderStore store, int index)
    {
        ref readonly YamlReaderRow row = ref RowAt(store, index);
        if (row.Kind == YamlReaderNodeKind.Alias && row.AliasTarget >= 0)
            return ref RowAt(store, row.AliasTarget);

        return ref row;
    }
}
