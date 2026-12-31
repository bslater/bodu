// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocument.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Unicode;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml.Document;

/// <summary>
/// Provides a read-only, high-performance document object model over TOML text, exposed as a flat index of row records
/// through lightweight <see cref="TomlElement" /> struct views rather than a tree of node objects.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="TomlDocument" /> holds the flat row store produced directly by the structural parser, so parsing
/// materializes neither an intermediate node tree nor a token list. Value-type scalars are decoded into the row, while
/// a string scalar is decoded on demand from the UTF-8 source the document retains, so a string is materialized only
/// when read. Keys are not decoded either until a property's name is asked for: a lookup by name compares the UTF-8
/// bytes of the name with each key's, and a name, once decoded, is kept and shared by the rows its key names. Every
/// <see cref="TomlElement" />, enumerator, and <see cref="TomlProperty" /> obtained from a document is valid only until
/// the document is disposed.
/// </para>
/// <para>
/// Call <see cref="Dispose" /> when finished to invalidate the document and the <see cref="TomlElement" /> views taken
/// from it; after disposal, any operation on such an element throws <see cref="ObjectDisposedException" />. A parsed
/// document rents its row store and its retained source from the shared array pools, so disposal returns those buffers;
/// neglecting to dispose leaks them back to the garbage collector rather than the pools.
/// </para>
/// <para>
/// The root value of a TOML document is always a table, so for a document produced by <see cref="Parse(string)" /> or
/// its overloads <see cref="RootElement" /> always reports <see cref="TomlValueKind.Table" />. A document produced
/// internally over a single value subtree may root any value kind.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// // The document owns a flat row store; dispose it (here via 'using') when finished.
/// // Every element view obtained from it is valid only until the document is disposed.
/// using TomlDocument document = TomlDocument.Parse("name = \"app\"\nport = 8080\n");
/// TomlElement root = document.RootElement;
///
/// string name = root.GetProperty("name").GetString();   // "app"
/// long port = root.GetProperty("port").GetInt64();       // 8080
///]]>
/// </code>
/// </example>
public sealed partial class TomlDocument
    : IDisposable
{
    /// <summary>The default maximum container nesting depth applied when the configured depth is zero or less. It equals <see cref="TomlLimits.AbsoluteMaxDepth" />, the hard ceiling any larger configured depth is clamped to.</summary>
    private const int DefaultMaxDepth = TomlLimits.AbsoluteMaxDepth;

    /// <summary>The longest property name, in UTF-16 code units, whose UTF-8 bytes a lookup in a parsed document encodes on the stack; a longer one is encoded into a rented buffer.</summary>
    private const int StackNameLength = 256;

    /// <summary>The longest property name, in UTF-16 code units, that a lookup in a parsed document encodes to compare with the bytes of the keys; a longer one is compared with each key's text instead.</summary>
    private const int MaxIndexedNameLength = 1 << 20;

    /// <summary>The UTF-8 encoding used to encode the <see cref="string" /> overload of <see cref="Parse(string)" />; invalid sequences are rejected rather than replaced.</summary>
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The row index of this document's root within <see cref="_rows" />, which is zero for a parsed document and for a value copied out of a read.</summary>
    private readonly int _rootIndex;

    /// <summary>The number of rows of <see cref="_rows" /> in use.</summary>
    private readonly int _rowCount;

    /// <summary>The number of bytes of <see cref="_escapedKeys" /> in use.</summary>
    private readonly int _escapedKeyCount;

    /// <summary>Whether the row store and <see cref="_source" /> were rented from the shared array pools and must be returned on disposal. A value copied out of a read owns its row store and shares the read's garbage-collected copy of the source, so it returns nothing.</summary>
    private readonly bool _pooled;

    /// <summary>The hashed key index the structural parser built for large tables, inherited so property lookups over those tables stay O(1); empty when no table crossed the builder's threshold.</summary>
    private TomlKeyIndex _index;

    /// <summary>The flat row store describing the parsed document, or <see langword="null" /> once the document has been disposed.</summary>
    private TomlReaderRow[]? _rows;

    /// <summary>The decoded key of each row, indexed by row and <see langword="null" /> for a row no key names. A value copied out of a read decodes every key when it is copied; a parsed document rents this when it first decodes a key and fills in each key the first time it is asked for. <see langword="null" /> until then, and once the document has been disposed.</summary>
    private string?[]? _keys;

    /// <summary>The cache through which a parsed document decodes a key the first time it is asked for, so that the rows one key names share one string, and the lock under which the document writes <see cref="_keys" /> and releases it; <see langword="null" /> until a key is first decoded.</summary>
    private KeyStringCache? _keyCache;

    /// <summary>The store of the decoded bytes of the keys spelled with escapes, which the rows of such keys refer to and the key index compares, or <see langword="null" />.</summary>
    private byte[]? _escapedKeys;

    /// <summary>The UTF-8 source the document retains so a string scalar can be decoded on demand, or <see langword="null" /> once the document has been disposed. A parsed document rents this from the shared array pool; a value copied out of a read shares the read's garbage-collected copy.</summary>
    private byte[]? _source;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocument" /> class over the supplied store and retained source.
    /// </summary>
    /// <param name="rows">The flat row store, of which the first <paramref name="rowCount" /> rows are in use.</param>
    /// <param name="rowCount">The number of rows in use.</param>
    /// <param name="keys">
    /// The decoded key of each row, or <see langword="null" /> for a parsed document, which decodes each key when it is
    /// first asked for.
    /// </param>
    /// <param name="escapedKeys">
    /// The store of the decoded bytes of the keys spelled with escapes, or <see langword="null" />.
    /// </param>
    /// <param name="escapedKeyCount">The number of bytes of <paramref name="escapedKeys" /> in use.</param>
    /// <param name="index">The builder's hashed key index for large tables, which may be empty.</param>
    /// <param name="rootIndex">The row index of this document's root.</param>
    /// <param name="source">The UTF-8 source retained for on-demand string decoding.</param>
    /// <param name="pooled">
    /// <see langword="true" /> when the buffers were rented from the shared pools and disposal must return them.
    /// </param>
    private TomlDocument(
        TomlReaderRow[] rows,
        int rowCount,
        string?[]? keys,
        byte[]? escapedKeys,
        int escapedKeyCount,
        TomlKeyIndex index,
        int rootIndex,
        byte[] source,
        bool pooled)
    {
        _rows = rows;
        _rowCount = rowCount;
        _keys = keys;
        _escapedKeys = escapedKeys;
        _escapedKeyCount = escapedKeyCount;
        _index = index;
        _rootIndex = rootIndex;
        _source = source;
        _pooled = pooled;
    }

    /// <summary>
    /// Gets the root element of the document.
    /// </summary>
    /// <value>
    /// A <see cref="TomlElement" /> positioned on the document's root value. For a document produced by
    /// <see cref="Parse(string)" /> or its overloads the root is always a table, so its
    /// <see cref="TomlElement.ValueKind" /> is <see cref="TomlValueKind.Table" />.
    /// </value>
    public TomlElement RootElement =>
        new(this, _rootIndex);

    /// <summary>
    /// Parses the supplied UTF-8 TOML bytes into a <see cref="TomlDocument" />.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <returns>A document over the parsed structure.</returns>
    /// <exception cref="TomlFormatException">Thrown when the bytes are not a valid TOML document.</exception>
    public static TomlDocument Parse(ReadOnlySpan<byte> utf8Toml) =>
        Parse(utf8Toml, default);

    /// <summary>
    /// Parses the supplied UTF-8 TOML bytes into a <see cref="TomlDocument" /> using the supplied options.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <param name="options">
    /// The document options controlling the specification version and maximum nesting depth.
    /// </param>
    /// <returns>A document over the parsed structure.</returns>
    /// <exception cref="TomlFormatException">
    /// Thrown when the bytes are not a valid TOML document, or nest deeper than the configured maximum.
    /// </exception>
    /// <remarks>
    /// A <see cref="TomlDocumentOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64; a document nested deeper than the effective limit throws
    /// <see cref="TomlFormatException" />.
    /// </remarks>
    public static TomlDocument Parse(ReadOnlySpan<byte> utf8Toml, TomlDocumentOptions options)
    {
        int maxDepth = options.MaxDepth <= 0 ? DefaultMaxDepth : Math.Min(options.MaxDepth, TomlLimits.AbsoluteMaxDepth);

        // Retain a copy of the source so string scalars can be decoded on demand; rent it so the retention costs no
        // managed allocation across repeated parses, and return it on disposal. The row store is rented too, and the
        // document takes it from the builder, which the thread keeps for its next parse.
        byte[] source = ArrayPool<byte>.Shared.Rent(utf8Toml.Length);
        TomlDocumentBuilder builder = TomlDocumentBuilder.Rent(options.SpecVersion, maxDepth);
        try
        {
            utf8Toml.CopyTo(source);

            // The keys are left undecoded: a lookup compares the UTF-8 bytes of a name with each key's, and a key is
            // decoded only when its name is asked for.
            builder.Build(source.AsSpan(0, utf8Toml.Length), decodeKeys: false, recordKeyOffsets: false);
            builder.TakeStore(out TomlReaderRow[] rows, out int rowCount, out _, out byte[]? escapedKeys, out int escapedKeyCount, out TomlKeyIndex index);

            // A large table's hashed key index is inherited from the builder rather than discarded, so property
            // lookups over it stay O(1) instead of degrading to a walk of its children.
            return new TomlDocument(rows, rowCount, null, escapedKeys, escapedKeyCount, index, 0, source, pooled: true);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(source);
            throw;
        }
        finally
        {
            builder.Return();
        }
    }

    /// <summary>
    /// Parses the supplied TOML text into a <see cref="TomlDocument" />.
    /// </summary>
    /// <param name="toml">The TOML source text.</param>
    /// <returns>A document over the parsed structure.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="toml" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="TomlFormatException">Thrown when the text is not a valid TOML document.</exception>
    /// <remarks>
    /// The text is encoded to UTF-8 and parsed by <see cref="Parse(ReadOnlySpan{byte})" />.
    /// </remarks>
    public static TomlDocument Parse(string toml)
    {
        ThrowHelper.ThrowIfNull(toml);

        return Parse(s_utf8.GetBytes(toml).AsSpan());
    }

    /// <summary>
    /// Parses the supplied TOML text into a <see cref="TomlDocument" /> using the supplied options.
    /// </summary>
    /// <param name="toml">The TOML source text.</param>
    /// <param name="options">
    /// The document options controlling the specification version and maximum nesting depth.
    /// </param>
    /// <returns>A document over the parsed structure.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="toml" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="TomlFormatException">
    /// Thrown when the text is not a valid TOML document, or nests deeper than the configured maximum.
    /// </exception>
    /// <remarks>
    /// The text is encoded to UTF-8 and parsed by <see cref="Parse(ReadOnlySpan{byte}, TomlDocumentOptions)" />. A
    /// <see cref="TomlDocumentOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64.
    /// </remarks>
    public static TomlDocument Parse(string toml, TomlDocumentOptions options)
    {
        ThrowHelper.ThrowIfNull(toml);

        return Parse(s_utf8.GetBytes(toml).AsSpan(), options);
    }

    /// <summary>
    /// Materializes the single complete value at the reader's current token into a <see cref="TomlDocument" /> whose
    /// root is that value.
    /// </summary>
    /// <param name="reader">The reader, positioned on the value's first token.</param>
    /// <returns>A document over the value's subtree, which may root any value kind.</returns>
    /// <remarks>
    /// On return the reader is positioned on the value's last token, matching the converter read contract. The
    /// serializer uses this entry point to materialize a <see cref="TomlElement" /> for an element-typed or
    /// <see cref="object" />-typed member. The returned document holds a copy of the value's rows, with their keys
    /// decoded, and shares the read's single garbage-collected source copy, so it holds nothing the read rents: it
    /// remains valid for as long as it is reachable, after the read has ended and returned its buffers, and never
    /// requires disposal.
    /// </remarks>
    internal static TomlDocument ParseValue(ref TomlDocumentReader reader)
    {
        TomlDocument document = CopyValue(ref reader);
        reader.Skip();

        return document;
    }

    /// <summary>
    /// Releases the row store and the retained source, and invalidates the document.
    /// </summary>
    /// <remarks>
    /// Disposal is idempotent: calling it more than once, from any number of threads, returns the buffers once and has
    /// no further effect. A parsed document returns its pooled row store and source buffer to the shared array pools; a
    /// value copied out of a read owns garbage-collected buffers and returns nothing. After disposal, every element,
    /// enumerator, and property obtained from the document throws <see cref="ObjectDisposedException" />.
    /// </remarks>
    public void Dispose()
    {
        TomlReaderRow[]? rows = Interlocked.Exchange(ref _rows, null);
        if (rows is null)
            return;

        byte[]? escapedKeys = _escapedKeys;
        byte[]? source = _source;
        if (!_pooled)
        {
            _keys = null;
            _escapedKeys = null;
            _source = null;
            return;
        }

        // A key decoded on another thread is written under the cache's lock after a check that the document is not
        // disposed, so once the lock is taken here no key is written to the buffer about to go back to the pool.
        if (Volatile.Read(ref _keyCache) is { } cache)
        {
            lock (cache)
            {
                if (_keys is { } keys)
                {
                    keys.AsSpan(0, _rowCount).Clear();
                    ArrayPool<string?>.Shared.Return(keys);
                    _keys = null;
                }

                cache.Release();
            }
        }

        _escapedKeys = null;
        _source = null;
        ArrayPool<TomlReaderRow>.Shared.Return(rows);

        if (escapedKeys is not null)
        {
            escapedKeys.AsSpan(0, _escapedKeyCount).Clear();
            ArrayPool<byte>.Shared.Return(escapedKeys);
        }

        _index.Release();
        if (source is not null)
            ArrayPool<byte>.Shared.Return(source);
    }

    /// <summary>
    /// Gets the kind of the value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The value kind.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal TomlValueKind GetKind(int index)
    {
        ref readonly TomlReaderRow row = ref RowAt(index);
        return ToValueKind(row.Kind, row.TokenType);
    }

    /// <summary>
    /// Gets the decoded string value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The string value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a string.</exception>
    internal string GetString(int index)
    {
        ref readonly TomlReaderRow row = ref ScalarRow(index, TomlValueKind.String);
        return Utf8TomlReader.DecodeString(_source!.AsSpan(row.StringContentStart, row.StringContentLength), row.StringHasEscapes);
    }

    /// <summary>
    /// Attempts to get the UTF-8 bytes of the string value at the supplied row index as the source holds them, which it
    /// does when the string has no escapes.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <param name="utf8Text">
    /// When this method returns <see langword="true" />, the bytes <see cref="GetString" /> decodes as UTF-8 to give
    /// the string's text; otherwise, an empty span. They are the document's own, valid until it is disposed.
    /// </param>
    /// <returns><see langword="true" /> when the string has no escapes; otherwise, <see langword="false" />.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a string.</exception>
    internal bool TryGetUnescapedString(int index, out ReadOnlySpan<byte> utf8Text)
    {
        ref readonly TomlReaderRow row = ref ScalarRow(index, TomlValueKind.String);
        if (row.StringHasEscapes)
        {
            utf8Text = default;
            return false;
        }

        utf8Text = _source!.AsSpan(row.StringContentStart, row.StringContentLength);
        return true;
    }

    /// <summary>
    /// Gets the decoded integer value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The 64-bit signed integer.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an integer.</exception>
    internal long GetInt64(int index) =>
        ScalarRow(index, TomlValueKind.Integer).AsInt64();

    /// <summary>
    /// Gets the decoded floating-point value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The IEEE 754 binary64 value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a float.</exception>
    internal double GetDouble(int index) =>
        ScalarRow(index, TomlValueKind.Float).AsDouble();

    /// <summary>
    /// Gets the decoded Boolean value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The Boolean value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a Boolean.</exception>
    internal bool GetBoolean(int index) =>
        ScalarRow(index, TomlValueKind.Boolean).AsBoolean();

    /// <summary>
    /// Gets the decoded offset date-time value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The offset date-time value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an offset date-time.</exception>
    internal DateTimeOffset GetDateTimeOffset(int index) =>
        ScalarRow(index, TomlValueKind.OffsetDateTime).AsDateTimeOffset();

    /// <summary>
    /// Gets the decoded local date-time value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The local date-time value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a local date-time.</exception>
    internal DateTime GetDateTime(int index) =>
        ScalarRow(index, TomlValueKind.LocalDateTime).AsDateTime();

    /// <summary>
    /// Gets the decoded local date value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The local date value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a local date.</exception>
    internal DateOnly GetDateOnly(int index) =>
        ScalarRow(index, TomlValueKind.LocalDate).AsDateOnly();

    /// <summary>
    /// Gets the decoded local time value at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The local time value.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a local time.</exception>
    internal TimeOnly GetTimeOnly(int index) =>
        ScalarRow(index, TomlValueKind.LocalTime).AsTimeOnly();

    /// <summary>
    /// Gets the number of elements in the array at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The element count.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an array.</exception>
    internal int GetArrayLength(int index)
    {
        ref readonly TomlReaderRow row = ref RowAt(index);
        if (row.Kind != TomlReaderNodeKind.Array)
            throw KindMismatch(TomlValueKind.Array, ToValueKind(row.Kind, row.TokenType));

        return row.ChildCount;
    }

    /// <summary>
    /// Resolves the row index of the element at the supplied position within the array at the supplied row index.
    /// </summary>
    /// <param name="index">The array's row index.</param>
    /// <param name="elementIndex">The zero-based position of the element to locate.</param>
    /// <returns>The row index of the requested element.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not an array.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="elementIndex" /> is negative or not less than the array length.
    /// </exception>
    internal int GetArrayElementRow(int index, int elementIndex)
    {
        ref readonly TomlReaderRow array = ref RowAt(index);
        if (array.Kind != TomlReaderNodeKind.Array)
            throw KindMismatch(TomlValueKind.Array, ToValueKind(array.Kind, array.TokenType));

        // Report the public element indexer's parameter name, which is the caller-facing contract for this guard.
        ThrowHelper.ThrowIfGreaterThanOrEqual((uint)elementIndex, (uint)array.ChildCount, nameof(index));

        int child = array.FirstChild;
        for (int i = 0; i < elementIndex; i++)
            child = RowAt(child).NextSibling;

        return child;
    }

    /// <summary>
    /// Gets the number of key/value pairs in the table at the supplied row index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>The pair count.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a table.</exception>
    internal int GetTablePairCount(int index)
    {
        ref readonly TomlReaderRow row = ref RowAt(index);
        if (row.Kind != TomlReaderNodeKind.Table)
            throw KindMismatch(TomlValueKind.Table, ToValueKind(row.Kind, row.TokenType));

        return row.ChildCount;
    }

    /// <summary>
    /// Gets the row index of the first child of the container at the supplied row index.
    /// </summary>
    /// <param name="index">The container's row index.</param>
    /// <returns>The row index of the first child, or <c>-1</c> when the container is empty.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal int FirstChildRow(int index) =>
        RowAt(index).FirstChild;

    /// <summary>
    /// Gets the row index of the sibling that follows the value at the supplied row index.
    /// </summary>
    /// <param name="index">The value's row index.</param>
    /// <returns>The row index of the next sibling, or <c>-1</c> when it is the last child.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal int NextSiblingRow(int index) =>
        RowAt(index).NextSibling;

    /// <summary>
    /// Creates the property for the table pair at the supplied row, whose value row also carries the key.
    /// </summary>
    /// <param name="pairRow">The row index of the pair's value, which also carries the key.</param>
    /// <returns>The property pairing the key with a view of the value on the same row.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal TomlProperty CreateProperty(int pairRow)
    {
        _ = RowAt(pairRow);
        return new TomlProperty(GetKeyString(pairRow), new TomlElement(this, pairRow));
    }

    /// <summary>
    /// Gets the row index of the table pair that follows the pair at the supplied row.
    /// </summary>
    /// <param name="pairRow">The row index of the current pair's value, which also carries the key.</param>
    /// <returns>The row index of the next pair, or <c>-1</c> when the current pair is the last.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    internal int NextPairRow(int pairRow) =>
        RowAt(pairRow).NextSibling;

    /// <summary>
    /// Attempts to locate the value of the property with the supplied name within the table at the supplied row index.
    /// </summary>
    /// <param name="tableIndex">The table's row index.</param>
    /// <param name="name">The property name to find.</param>
    /// <param name="valueRow">When this method returns, the row index of the matching value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when a matching property was found; otherwise <see langword="false" />.
    /// </returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not a table.</exception>
    internal bool TryGetProperty(int tableIndex, string name, out int valueRow)
    {
        ref readonly TomlReaderRow table = ref RowAt(tableIndex);
        if (table.Kind != TomlReaderNodeKind.Table)
            throw KindMismatch(TomlValueKind.Table, ToValueKind(table.Kind, table.TokenType));

        // A parsed document compares the UTF-8 bytes of the name with each key's, through the inherited hash index for
        // a table the builder indexed, so it decodes no key; a value copied out of a read decoded its keys when it was
        // copied and compares them.
        if (_pooled && name.Length <= MaxIndexedNameLength)
            return TryGetPropertyByUtf8(tableIndex, (table.Flags & TomlReaderRowFlags.Indexed) != 0, name, out valueRow);

        TomlReaderRow[] rows = _rows!;
        int child = table.FirstChild;
        while (child >= 0)
        {
            if (string.Equals(GetKeyString(child), name, StringComparison.Ordinal))
            {
                valueRow = child;
                return true;
            }

            child = rows[child].NextSibling;
        }

        valueRow = 0;
        return false;
    }

    /// <summary>
    /// Gets the decoded key of the row at the supplied index, decoding it the first time a parsed document is asked for
    /// it.
    /// </summary>
    /// <param name="row">The index of a row a key names.</param>
    /// <returns>The key's text.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    private string GetKeyString(int row)
    {
        string?[]? keys = Volatile.Read(ref _keys);
        return (keys is null ? null : Volatile.Read(ref keys[row])) ?? DecodeKey(row);
    }

    /// <summary>
    /// Decodes the key of the row at the supplied index of a parsed document and keeps it for the next request.
    /// </summary>
    /// <param name="row">The index of a row a key names.</param>
    /// <returns>The key's text, the same string for every row the key names.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <remarks>
    /// The decoding and the write run under the lock of the key cache, which disposal takes before it returns the
    /// decoded keys and the cache's buffers to the pools, and only while the document is not disposed; a reader that
    /// finds a key already decoded takes no lock.
    /// </remarks>
    private string DecodeKey(int row)
    {
        KeyStringCache cache = Volatile.Read(ref _keyCache) ?? CreateKeyCache();
        lock (cache)
        {
            TomlReaderRow[] rows = EnsureNotDisposed();
            string?[] keys = _keys ??= RentKeys();
            if (keys[row] is { } decoded)
                return decoded;

            decoded = cache.GetString(rows[row].GetKey(_source, _escapedKeys));
            Volatile.Write(ref keys[row], decoded);
            return decoded;
        }
    }

    /// <summary>
    /// Creates the key cache of a parsed document, unless another thread has just created it.
    /// </summary>
    /// <returns>The document's key cache.</returns>
    private KeyStringCache CreateKeyCache()
    {
        var created = new KeyStringCache();
        return Interlocked.CompareExchange(ref _keyCache, created, null) ?? created;
    }

    /// <summary>
    /// Rents the buffer of a parsed document's decoded keys, cleared over the rows in use.
    /// </summary>
    /// <returns>The buffer.</returns>
    private string?[] RentKeys()
    {
        string?[] keys = ArrayPool<string?>.Shared.Rent(_rowCount);
        keys.AsSpan(0, _rowCount).Clear();
        return keys;
    }

    /// <summary>
    /// Maps a row's node kind and scalar token type to the public value kind.
    /// </summary>
    /// <param name="kind">The row's node kind.</param>
    /// <param name="tokenType">The row's scalar token type, which distinguishes the scalar kinds.</param>
    /// <returns>The value kind.</returns>
    private static TomlValueKind ToValueKind(TomlReaderNodeKind kind, TomlTokenType tokenType) =>
        kind switch
        {
            TomlReaderNodeKind.Table => TomlValueKind.Table,
            TomlReaderNodeKind.Array => TomlValueKind.Array,
            _ => tokenType switch
            {
                TomlTokenType.String => TomlValueKind.String,
                TomlTokenType.Integer => TomlValueKind.Integer,
                TomlTokenType.Float => TomlValueKind.Float,
                TomlTokenType.Boolean => TomlValueKind.Boolean,
                TomlTokenType.OffsetDateTime => TomlValueKind.OffsetDateTime,
                TomlTokenType.LocalDateTime => TomlValueKind.LocalDateTime,
                TomlTokenType.LocalDate => TomlValueKind.LocalDate,
                _ => TomlValueKind.LocalTime,
            },
        };

    /// <summary>
    /// Copies the value at the reader's current token, and everything beneath it, into a document of its own.
    /// </summary>
    /// <param name="reader">The reader, positioned on the value's first token.</param>
    /// <returns>A document whose root, at row zero, is a copy of the value.</returns>
    /// <remarks>
    /// The value's rows are visited breadth first, so that the children of each container take consecutive rows of the
    /// copy, after the rows of everything visited before them: a container's children are linked to the row that
    /// follows each, and the last to none. The rows keep their offsets into the source, which the copy shares, and the
    /// keys are decoded, so the copy needs neither the read's row store nor its store of escaped keys. The copy has no
    /// key index, so a lookup walks a table's children, as a lookup in a table below the index threshold does.
    /// </remarks>
    private static TomlDocument CopyValue(ref TomlDocumentReader reader)
    {
        byte[] source = reader.GetOwnedSource();
        int root = reader.CurrentRowIndex;
        if (root < 0)
            return new TomlDocument([], 0, [], null, 0, default, root, source, pooled: false);

        TomlReaderRow[] rows = reader.Rows;
        int[] order = ArrayPool<int>.Shared.Rent(16);
        try
        {
            int count = 0;
            order[count++] = root;
            for (int visited = 0; visited < count; visited++)
            {
                ref readonly TomlReaderRow row = ref rows[order[visited]];
                if (row.Kind == TomlReaderNodeKind.Scalar)
                    continue;

                for (int child = row.FirstChild; child >= 0; child = rows[child].NextSibling)
                {
                    if (count == order.Length)
                        order = GrowOrder(order, count);

                    order[count++] = child;
                }
            }

            var copy = new TomlReaderRow[count];
            var keys = new string?[count];
            for (int i = 0; i < count; i++)
            {
                copy[i] = rows[order[i]];
                copy[i].Flags &= ~TomlReaderRowFlags.Indexed;
            }

            copy[0].NextSibling = -1;
            int next = 1;
            for (int i = 0; i < count; i++)
            {
                ref TomlReaderRow container = ref copy[i];
                if (container.Kind == TomlReaderNodeKind.Scalar)
                    continue;

                int children = container.ChildCount;
                if (children == 0)
                {
                    container.FirstChild = -1;
                    container.LastChild = -1;
                    continue;
                }

                bool table = container.Kind == TomlReaderNodeKind.Table;
                container.FirstChild = next;
                container.LastChild = next + children - 1;
                for (int c = next; c < next + children; c++)
                {
                    copy[c].NextSibling = c < next + children - 1 ? c + 1 : -1;
                    if (table)
                        keys[c] = reader.GetKeyString(order[c]);
                }

                next += children;
            }

            return new TomlDocument(copy, count, keys, null, 0, default, 0, source, pooled: false);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(order);
        }
    }

    /// <summary>
    /// Moves the rows visited so far to a rented buffer of twice the size, returning the outgrown one to the pool.
    /// </summary>
    /// <param name="order">The full buffer of visited rows.</param>
    /// <param name="count">The number of visited rows it holds.</param>
    /// <returns>The larger buffer, holding the same rows first.</returns>
    private static int[] GrowOrder(int[] order, int count)
    {
        int[] larger = ArrayPool<int>.Shared.Rent(order.Length * 2);
        order.AsSpan(0, count).CopyTo(larger);
        ArrayPool<int>.Shared.Return(order);
        return larger;
    }

    /// <summary>
    /// Throws the exception a list's indexer throws for an index outside the list, which is what an access outside the
    /// row store threw while the rows were held in a list.
    /// </summary>
    /// <param name="index">The index outside the store.</param>
    /// <exception cref="ArgumentOutOfRangeException">Always.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowIndexOutOfRange(int index) =>
        _ = new List<TomlReaderRow>(0)[index];

    /// <summary>
    /// Creates the exception thrown when an accessor is invoked on an element of the wrong kind.
    /// </summary>
    /// <param name="required">The kind the accessor requires.</param>
    /// <param name="actual">The actual kind of the element.</param>
    /// <returns>The exception to throw.</returns>
    private static InvalidOperationException KindMismatch(TomlValueKind required, TomlValueKind actual) =>
        new(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Op_Invalid_ElementKindMismatch, required, actual));

    /// <summary>
    /// Looks a property up in a table of a parsed document by the UTF-8 bytes of its name: through the hashed key index
    /// for a table the builder indexed, and otherwise by comparing the bytes of each child's key.
    /// </summary>
    /// <param name="tableIndex">The table's row index.</param>
    /// <param name="indexed">Whether the hashed key index covers the table.</param>
    /// <param name="name">The property name to find, of at most <see cref="MaxIndexedNameLength" /> code units.</param>
    /// <param name="valueRow">When this method returns, the row index of the matching value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when a matching property was found; otherwise <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// A name that is not well-formed UTF-16, holding an unpaired surrogate, has no UTF-8 encoding, and matches no key,
    /// since every key decodes from UTF-8 or from escapes that name Unicode scalar values; so it is reported missing,
    /// as comparing it with each key's text reports it.
    /// </remarks>
    private bool TryGetPropertyByUtf8(int tableIndex, bool indexed, string name, out int valueRow)
    {
        byte[]? rented = null;
        Span<byte> buffer = name.Length <= StackNameLength
            ? stackalloc byte[StackNameLength * 3]
            : (rented = ArrayPool<byte>.Shared.Rent(name.Length * 3));
        try
        {
            if (Utf8.FromUtf16(name, buffer, out _, out int written, replaceInvalidSequences: false) != OperationStatus.Done)
            {
                valueRow = 0;
                return false;
            }

            ReadOnlySpan<byte> key = buffer[..written];
            int found = indexed ? _index.Find(tableIndex, key, TomlKeyIndex.Hash(tableIndex, key), _rows, _source, _escapedKeys) : FindChild(tableIndex, key);
            valueRow = found >= 0 ? found : 0;
            return found >= 0;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>
    /// Finds the child of a table of a parsed document whose key is the supplied UTF-8 bytes.
    /// </summary>
    /// <param name="tableIndex">The table's row index.</param>
    /// <param name="key">The UTF-8 bytes of the key to find.</param>
    /// <returns>The row index of the matching child, or <c>-1</c> when none matches.</returns>
    /// <remarks>
    /// Every key is held as the UTF-8 bytes of its text, so two keys are equal exactly when their bytes are, and the
    /// comparison is the ordinal comparison of the texts.
    /// </remarks>
    private int FindChild(int tableIndex, ReadOnlySpan<byte> key)
    {
        TomlReaderRow[] rows = _rows!;
        ReadOnlySpan<byte> source = _source;
        ReadOnlySpan<byte> escapedKeys = _escapedKeys;
        for (int child = rows[tableIndex].FirstChild; child >= 0; child = rows[child].NextSibling)
        {
            ref readonly TomlReaderRow candidate = ref rows[child];
            if (candidate.KeyByteCount == key.Length && candidate.GetKey(source, escapedKeys).SequenceEqual(key))
                return child;
        }

        return -1;
    }

    /// <summary>
    /// Returns the scalar row at the supplied index, requiring it to be of the supplied kind.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <param name="required">The scalar kind the accessor requires.</param>
    /// <returns>The scalar row, from which the typed value is decoded by the caller.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the element is not of the required kind.</exception>
    private ref readonly TomlReaderRow ScalarRow(int index, TomlValueKind required)
    {
        ref readonly TomlReaderRow row = ref RowAt(index);
        TomlValueKind kind = ToValueKind(row.Kind, row.TokenType);
        if (kind != required)
            throw KindMismatch(required, kind);

        return ref row;
    }

    /// <summary>
    /// Ensures the document has not been disposed and returns its row store.
    /// </summary>
    /// <returns>The flat row store.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    private TomlReaderRow[] EnsureNotDisposed() =>
        _rows ?? throw new ObjectDisposedException(nameof(TomlDocument));

    /// <summary>
    /// Gets a read-only reference to the row at the supplied index, so that reading a field does not copy the whole row
    /// out of the store.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <returns>A reference to the row in the store.</returns>
    /// <exception cref="ObjectDisposedException">Thrown when the document has been disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="index" /> is outside the rows in use, as the list the rows were once held in threw
    /// it; the rented buffer may be longer than the rows in use.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref readonly TomlReaderRow RowAt(int index)
    {
        TomlReaderRow[] rows = EnsureNotDisposed();
        if ((uint)index >= (uint)_rowCount)
            ThrowIndexOutOfRange(index);

        return ref rows[index];
    }
}
