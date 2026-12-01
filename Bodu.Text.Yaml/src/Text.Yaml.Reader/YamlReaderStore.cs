// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlReaderStore.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Holds what one parse of a YAML document produces and what its readers need afterwards: the row store, the UTF-8
/// source the rows' offsets and text spans refer to, the decoded text of the scalars and keys whose escapes, folds or
/// line joins had to be decoded, and the names of anchors, tags and aliases.
/// </summary>
/// <remarks>
/// <para>
/// The rows and the decoded text grow in buffers rented from the shared pools. A pooled store also rents its source,
/// and returns every rented buffer when it is released: the serializer releases its store when the deserialization
/// ends, and a <see cref="Document.YamlDocument" /> when it is disposed. An unpooled store, which the public
/// <see cref="Utf8YamlReader" /> constructors and the multi-document parse create, never returns its buffers, which are
/// reclaimed with it by the garbage collector, so no reader of it needs to be disposed.
/// </para>
/// <para>
/// A store that a document views through <see cref="Document.YamlDocument" />'s subtree view is marked shared, and a
/// shared store is never released, so a buffer the document reads never returns to a pool while the document is alive.
/// A store is used by one thread at a time while it is parsed and read through a reader; a shared store is only read
/// afterwards, which any number of threads may do at once.
/// </para>
/// </remarks>
internal sealed partial class YamlReaderStore
{
    /// <summary>The smallest row buffer the store rents.</summary>
    private const int MinimumRowCapacity = 16;

    /// <summary>The number of source bytes per row a document of data typically holds, by which the first row buffer is sized so that the rows of most documents are never copied to a larger one.</summary>
    private const int SourceBytesPerRow = 16;

    /// <summary>The share of an unpooled store's row buffer, as a right shift of its length, that may go unused when the parse ends without the rows being moved to a buffer of exactly their number.</summary>
    private const int UnusedRowShift = 2;

    /// <summary>The length from which <see cref="ReserveRows" /> allocates a store's first row buffer for it rather than leaving it to be rented: a buffer this long is a large object, which moving the rows to an exact array would allocate in full a second time.</summary>
    private const int AllocatedRowBufferLength = 2048;

    /// <summary>The smallest decoded-text buffer the store rents.</summary>
    private const int MinimumTextCapacity = 256;

    /// <summary>The number of frames a reader's first frame buffer holds.</summary>
    private const int InitialFrameCapacity = 8;

    /// <summary>The store the serializer reuses on this thread, or <see langword="null" /> while a deserialization on this thread holds it.</summary>
    [ThreadStatic]
    private static YamlReaderStore? s_cached;

    /// <summary>The row buffer, of which the first <see cref="_rowCount" /> rows are in use.</summary>
    private YamlReaderRow[] _rows = [];

    /// <summary>The number of rows in use.</summary>
    private int _rowCount;

    /// <summary>Whether <see cref="_rows" /> was rented from the shared pool, to which it returns when it is outgrown, trimmed or released, rather than allocated for the store by <see cref="ReserveRows" />.</summary>
    private bool _rowsRented;

    /// <summary>The UTF-8 source, of which the first <see cref="_sourceLength" /> bytes hold the document.</summary>
    private byte[] _source = [];

    /// <summary>The number of bytes of <see cref="_source" /> that hold the document.</summary>
    private int _sourceLength;

    /// <summary>Indicates whether <see cref="_source" /> was rented from the shared pool, and so is returned when the store is released.</summary>
    private bool _sourceRented;

    /// <summary>The decoded-text buffer, of which the first <see cref="_textLength" /> bytes are in use.</summary>
    private byte[] _text = [];

    /// <summary>The number of bytes of <see cref="_text" /> in use.</summary>
    private int _textLength;

    /// <summary>The names of the anchors, tags and aliases the rows refer to, or <see langword="null" /> until the first is added.</summary>
    private string[]? _names;

    /// <summary>The number of names in <see cref="_names" />.</summary>
    private int _nameCount;

    /// <summary>The anchors and tags of the nodes that have either, by the one-based index a row holds, or <see langword="null" /> until the first is added.</summary>
    private NodeProperties[]? _properties;

    /// <summary>The number of entries in <see cref="_properties" />.</summary>
    private int _propertyCount;

    /// <summary>The cache through which a reader decodes property names, so that a key the document repeats is one string; <see langword="null" /> until the first property name is read.</summary>
    private KeyStringCache? _keys;

    /// <summary>A frame buffer kept for the next reader of a reused store, or <see langword="null" /> when none is kept.</summary>
    private Utf8YamlReader.Frame[]? _frames;

    /// <summary>Indicates whether the row and decoded-text buffers are returned to the shared pools when the store is released.</summary>
    private bool _pooled;

    /// <summary>Indicates whether a document views the store, which therefore must never be released.</summary>
    private bool _shared;

    /// <summary>
    /// Initializes a new instance of the <see cref="YamlReaderStore" /> class.
    /// </summary>
    /// <param name="pooled">
    /// <see langword="true" /> to return the rented buffers to the shared pools when the store is released;
    /// <see langword="false" /> to leave them to the garbage collector.
    /// </param>
    internal YamlReaderStore(bool pooled)
    {
        _pooled = pooled;
    }

    /// <summary>
    /// Gets the row buffer, which may be longer than the number of rows in use.
    /// </summary>
    /// <value>The row buffer, with the document root at index zero.</value>
    internal YamlReaderRow[] Rows => _rows;

    /// <summary>
    /// Gets the number of rows in use, which is also the index the next row added receives.
    /// </summary>
    /// <value>The row count.</value>
    internal int RowCount => _rowCount;

    /// <summary>
    /// Gets the UTF-8 source buffer, which may be longer than the document.
    /// </summary>
    /// <value>The source buffer.</value>
    internal byte[] Source => _source;

    /// <summary>
    /// Gets the number of bytes of <see cref="Source" /> that hold the document.
    /// </summary>
    /// <value>The source length.</value>
    internal int SourceLength => _sourceLength;

    /// <summary>
    /// Gets the decoded-text buffer, which may be longer than the text in use.
    /// </summary>
    /// <value>The decoded-text buffer.</value>
    internal byte[] TextBuffer => _text;

    /// <summary>
    /// Gets or sets the number of bytes of decoded text in use, which is also where the next decoded byte goes.
    /// </summary>
    /// <value>The decoded-text length; it is set only to shorten the text being decoded.</value>
    internal int TextLength
    {
        get => _textLength;
        set => _textLength = value;
    }

    /// <summary>
    /// Gets the number of names of anchors, tags and aliases the store holds.
    /// </summary>
    /// <value>The name count.</value>
    internal int NameCount => _nameCount;

    /// <summary>
    /// Gets the number of nodes the store records an anchor or a tag for.
    /// </summary>
    /// <value>The count of node property entries.</value>
    internal int PropertyCount => _propertyCount;

    /// <summary>
    /// Gets a value indicating whether a document views the store, so that it is never released.
    /// </summary>
    /// <value><see langword="true" /> when the store is shared; otherwise <see langword="false" />.</value>
    internal bool IsShared => _shared;

    /// <summary>
    /// Gets a reference to the row at the supplied index.
    /// </summary>
    /// <param name="index">The row index, below <see cref="RowCount" />.</param>
    /// <value>A reference to the row in the buffer.</value>
    internal ref YamlReaderRow this[int index] =>
        ref _rows[index];

    /// <summary>
    /// Takes the store the serializer reuses on this thread, or a new pooled store when a deserialization on this
    /// thread already holds it.
    /// </summary>
    /// <returns>An empty pooled store, held by the caller until it calls <see cref="Return" />.</returns>
    internal static YamlReaderStore Rent()
    {
        YamlReaderStore? store = s_cached;
        if (store is null)
            return new YamlReaderStore(pooled: true);

        s_cached = null;
        return store;
    }

    /// <summary>
    /// Ends a deserialization's use of a store it rented: releases the store and keeps it for the next deserialization
    /// on this thread, unless a document views it, in which case the store and its buffers are left to that document.
    /// </summary>
    /// <param name="store">The store <see cref="Rent" /> returned.</param>
    /// <param name="frames">
    /// The frame buffer the store's reader ended with, kept for the next reader, or <see langword="null" /> when no
    /// reader was made over the store.
    /// </param>
    internal static void Return(YamlReaderStore store, Utf8YamlReader.Frame[]? frames)
    {
        store.ReleaseKeyCache();
        if (store._shared)
            return;

        store.Release();
        if (frames is not null)
            store._frames = frames;

        s_cached = store;
    }

    /// <summary>
    /// Uses a buffer as the store's source without copying it.
    /// </summary>
    /// <param name="source">The UTF-8 source, which the store does not modify.</param>
    /// <param name="length">The number of bytes of <paramref name="source" /> that hold the document.</param>
    internal void SetSource(byte[] source, int length)
    {
        _source = source;
        _sourceLength = length;
        _sourceRented = false;
    }

    /// <summary>
    /// Copies UTF-8 source into a buffer rented from the shared pool, which the store returns when it is released.
    /// </summary>
    /// <param name="source">The UTF-8 source.</param>
    internal void CopySource(ReadOnlySpan<byte> source)
    {
        byte[] buffer = source.Length == 0 ? [] : ArrayPool<byte>.Shared.Rent(source.Length);
        source.CopyTo(buffer);
        _source = buffer;
        _sourceLength = source.Length;
        _sourceRented = buffer.Length > 0;
    }

    /// <summary>
    /// Encodes source text as UTF-8 into a buffer rented from the shared pool, which the store returns when it is
    /// released, replacing an unpaired surrogate as <see cref="Encoding.UTF8" /> replaces it.
    /// </summary>
    /// <param name="source">The source text.</param>
    internal void EncodeSource(string source)
    {
        int length = Encoding.UTF8.GetByteCount(source);
        byte[] buffer = length == 0 ? [] : ArrayPool<byte>.Shared.Rent(length);
        int written = Encoding.UTF8.GetBytes(source, buffer);
        _source = buffer;
        _sourceLength = written;
        _sourceRented = buffer.Length > 0;
    }

    /// <summary>
    /// Appends a row of the given kind with no children, siblings, key, names or alias target.
    /// </summary>
    /// <param name="kind">The structural kind of the node.</param>
    /// <param name="offset">The byte offset in the source at which the node begins.</param>
    /// <param name="index">When the method returns, the index of the new row.</param>
    /// <returns>A reference to the new row, valid until the next row is added.</returns>
    internal ref YamlReaderRow AddRow(YamlReaderNodeKind kind, int offset, out int index)
    {
        index = _rowCount;
        if (index == _rows.Length)
            GrowRows();

        ref YamlReaderRow row = ref _rows[index];
        row = YamlReaderRow.Create(kind, offset);
        _rowCount = index + 1;
        return ref row;
    }

    /// <summary>
    /// Empties the row store for the next document of a stream, keeping its buffer.
    /// </summary>
    internal void ClearRows() =>
        _rowCount = 0;

    /// <summary>
    /// Moves the rows to a larger buffer, as <see cref="AddRow" /> does when it fills one, for a caller that writes the
    /// rows to the buffer itself.
    /// </summary>
    /// <param name="count">The number of rows the caller has written, which the larger buffer receives.</param>
    /// <returns>The larger row buffer.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal YamlReaderRow[] GrowRowBuffer(int count)
    {
        _rowCount = count;
        GrowRows();
        return _rows;
    }

    /// <summary>
    /// Sets the number of rows in use, for a caller that wrote the rows to the buffer itself.
    /// </summary>
    /// <param name="count">The number of rows in use, at most the length of <see cref="Rows" />.</param>
    internal void SetRowCount(int count) =>
        _rowCount = count;

    /// <summary>
    /// Copies the rows in use to a new array of exactly their number.
    /// </summary>
    /// <returns>A copy of the rows.</returns>
    internal YamlReaderRow[] CopyRows() =>
        _rows.AsSpan(0, _rowCount).ToArray();

    /// <summary>
    /// Creates an unpooled store over the rows of one document of a stream, which reads the source, the decoded text
    /// and the names of this store.
    /// </summary>
    /// <param name="rows">The document's rows, exactly as many as it has.</param>
    /// <returns>The document's store.</returns>
    internal YamlReaderStore CreateDocumentStore(YamlReaderRow[] rows)
    {
        var store = new YamlReaderStore(pooled: false)
        {
            _rows = rows,
            _rowCount = rows.Length,
        };
        store.ShareBuffersOf(this);
        return store;
    }

    /// <summary>
    /// Makes the store read the source, decoded text and names of another store, as they are now.
    /// </summary>
    /// <param name="other">The store whose buffers are read.</param>
    internal void ShareBuffersOf(YamlReaderStore other)
    {
        _source = other._source;
        _sourceLength = other._sourceLength;
        _text = other._text;
        _textLength = other._textLength;
        _names = other._names;
        _nameCount = other._nameCount;
        _properties = other._properties;
        _propertyCount = other._propertyCount;
    }

    /// <summary>
    /// Makes room for at least the supplied number of further decoded bytes.
    /// </summary>
    /// <param name="count">The number of bytes about to be appended.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void EnsureText(int count)
    {
        if (_text.Length - _textLength < count)
            GrowText(count);
    }

    /// <summary>
    /// Appends a byte to the decoded text.
    /// </summary>
    /// <param name="value">The byte to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AppendText(byte value)
    {
        if (_textLength == _text.Length)
            GrowText(1);

        _text[_textLength++] = value;
    }

    /// <summary>
    /// Appends bytes to the decoded text.
    /// </summary>
    /// <param name="value">The bytes to append.</param>
    internal void AppendText(ReadOnlySpan<byte> value)
    {
        EnsureText(value.Length);
        value.CopyTo(_text.AsSpan(_textLength));
        _textLength += value.Length;
    }

    /// <summary>
    /// Appends a byte to the decoded text a number of times.
    /// </summary>
    /// <param name="value">The byte to append.</param>
    /// <param name="count">The number of times to append it.</param>
    internal void AppendText(byte value, int count)
    {
        if (count <= 0)
            return;

        EnsureText(count);
        _text.AsSpan(_textLength, count).Fill(value);
        _textLength += count;
    }

    /// <summary>
    /// Appends a source span to the decoded text.
    /// </summary>
    /// <param name="start">The byte offset in the source at which the span begins.</param>
    /// <param name="length">The byte length of the span.</param>
    internal void AppendSourceText(int start, int length) =>
        AppendText(_source.AsSpan(start, length));

    /// <summary>
    /// Adds a name to the name table.
    /// </summary>
    /// <param name="name">The anchor, tag or alias name.</param>
    /// <returns>The name's one-based index, which a row holds to refer to it.</returns>
    internal int AddName(string name)
    {
        string[] names = _names ??= new string[4];
        if (_nameCount == names.Length)
            Array.Resize(ref _names, names.Length * 2);

        _names![_nameCount++] = name;
        return _nameCount;
    }

    /// <summary>
    /// Gets a name a row refers to.
    /// </summary>
    /// <param name="index">The name's one-based index, or zero for none.</param>
    /// <returns>The name, or <see langword="null" /> when <paramref name="index" /> is zero.</returns>
    internal string? NameAt(int index) =>
        index == 0 ? null : _names![index - 1];

    /// <summary>
    /// Gets the anchor of a node.
    /// </summary>
    /// <param name="row">The node's row.</param>
    /// <returns>The one-based index of the anchor's name, or zero when the node has no anchor.</returns>
    internal int AnchorOf(ref YamlReaderRow row) =>
        row.Properties == 0 ? 0 : _properties![row.Properties - 1].Anchor;

    /// <summary>
    /// Gets the tag of a node.
    /// </summary>
    /// <param name="row">The node's row.</param>
    /// <returns>The one-based index of the tag's name, or zero when the node has no tag.</returns>
    internal int TagOf(ref YamlReaderRow row) =>
        row.Properties == 0 ? 0 : _properties![row.Properties - 1].Tag;

    /// <summary>
    /// Sets the anchor of a node.
    /// </summary>
    /// <param name="row">The node's row.</param>
    /// <param name="name">The one-based index of the anchor's name.</param>
    internal void SetAnchor(ref YamlReaderRow row, int name) =>
        PropertiesOf(ref row).Anchor = name;

    /// <summary>
    /// Sets the tag of a node.
    /// </summary>
    /// <param name="row">The node's row.</param>
    /// <param name="name">The one-based index of the tag's name.</param>
    internal void SetTag(ref YamlReaderRow row, int name) =>
        PropertiesOf(ref row).Tag = name;

    /// <summary>
    /// Gets the bytes of a text.
    /// </summary>
    /// <param name="text">The text, in the source or the decoded-text buffer.</param>
    /// <returns>The text's UTF-8 bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> GetSpan(YamlText text) =>
        (text.Decoded ? _text : _source).AsSpan(text.Start, text.Length);

    /// <summary>
    /// Decodes a text to a new string.
    /// </summary>
    /// <param name="text">The text, in the source or the decoded-text buffer.</param>
    /// <returns>The decoded string, <see cref="string.Empty" /> for empty text.</returns>
    internal string GetString(YamlText text) =>
        text.Length == 0 ? string.Empty : Encoding.UTF8.GetString(GetSpan(text));

    /// <summary>
    /// Decodes the text of a property name through the store's key cache, so that a key the document repeats is read as
    /// the string decoded the first time.
    /// </summary>
    /// <param name="key">The key's text.</param>
    /// <returns>The decoded key, equal to the string <see cref="GetString" /> decodes from the same text.</returns>
    /// <remarks>
    /// The cache is not safe for concurrent use, so only a reader, on the thread that reads it, calls this.
    /// </remarks>
    internal string GetKeyString(YamlText key) =>
        key.Length == 0 ? string.Empty : (_keys ??= new KeyStringCache()).GetString(GetSpan(key));

    /// <summary>
    /// Takes a frame buffer for a reader of the store: the one a previous reader of a reused store ended with, or a new
    /// one.
    /// </summary>
    /// <returns>A frame buffer.</returns>
    internal Utf8YamlReader.Frame[] TakeFrames()
    {
        Utf8YamlReader.Frame[]? frames = _frames;
        _frames = null;
        return frames ?? new Utf8YamlReader.Frame[InitialFrameCapacity];
    }

    /// <summary>
    /// Moves the rows and the decoded text of an unpooled store, which is never released, from their rented buffers to
    /// arrays of exactly the size in use, returning the rented buffers to the shared pools, and moves rows allocated
    /// for the store only when more than a quarter of their buffer is unused; a pooled store is left as it is.
    /// </summary>
    /// <remarks>
    /// A rented buffer is up to twice as long as the rows it holds, so an unpooled store keeps no more than its
    /// document needs, and the buffers it grew in serve the next parse. The buffer <see cref="ReserveRows" /> allocated
    /// is sized by the lines of the source, so a document's rows usually fill it and are kept where they are, sparing a
    /// copy of every row and a second large allocation.
    /// </remarks>
    internal void TrimToSize()
    {
        if (_pooled)
            return;

        TrimRows();
        byte[] text = _text;
        if (text.Length > 0)
        {
            byte[] exact = GC.AllocateUninitializedArray<byte>(_textLength);
            text.AsSpan(0, _textLength).CopyTo(exact);
            _text = exact;
            ArrayPool<byte>.Shared.Return(text);
        }
    }

    /// <summary>
    /// Moves the rows of an unpooled store from a rented buffer to an array of exactly their number, returning the
    /// rented buffer to the shared pool, and moves rows allocated for the store only when more than a quarter of their
    /// buffer is unused.
    /// </summary>
    private void TrimRows()
    {
        YamlReaderRow[] rows = _rows;
        if (_rowsRented || rows.Length - _rowCount > rows.Length >> UnusedRowShift)
        {
            YamlReaderRow[] exact = GC.AllocateUninitializedArray<YamlReaderRow>(_rowCount);
            rows.AsSpan(0, _rowCount).CopyTo(exact);
            _rows = exact;
            if (_rowsRented)
                ArrayPool<YamlReaderRow>.Shared.Return(rows);

            _rowsRented = false;
        }
    }

    /// <summary>
    /// Marks the store as viewed by a document, so that it is never released and its buffers stay with the document.
    /// </summary>
    /// <remarks>
    /// A reader's store that gave its rows up to a later reader reads its source again first, so that the document
    /// views rows of its own.
    /// </remarks>
    internal void MarkShared()
    {
        if (_rows == s_rowsGivenUp)
            _ = ReadRowsAgain();

        _shared = true;
    }

    /// <summary>
    /// Returns the rented buffers of a pooled store to the shared pools and empties the store, so that a later parse
    /// may reuse it; an unpooled or shared store is left as it is.
    /// </summary>
    /// <remarks>
    /// The rows and the decoded text hold no object reference, so their buffers are returned as they are; the name
    /// table, which holds strings, is cleared and kept.
    /// </remarks>
    internal void Release()
    {
        if (!_pooled || _shared)
            return;

        YamlReaderRow[] rows = _rows;
        bool rowsRented = _rowsRented;
        _rows = [];
        _rowCount = 0;
        _rowsRented = false;
        if (rowsRented)
            ArrayPool<YamlReaderRow>.Shared.Return(rows);

        byte[] text = _text;
        _text = [];
        _textLength = 0;
        if (text.Length > 0)
            ArrayPool<byte>.Shared.Return(text);

        byte[] source = _source;
        bool rented = _sourceRented;
        _source = [];
        _sourceLength = 0;
        _sourceRented = false;
        if (rented)
            ArrayPool<byte>.Shared.Return(source);

        if (_names is { } names)
            names.AsSpan(0, _nameCount).Clear();

        _nameCount = 0;
        _propertyCount = 0;
        ReleaseKeyCache();
    }

    /// <summary>
    /// Gets the properties entry of a node, adding an empty one when the node has none.
    /// </summary>
    /// <param name="row">The node's row.</param>
    /// <returns>A reference to the node's entry, valid until the next entry is added.</returns>
    private ref NodeProperties PropertiesOf(ref YamlReaderRow row)
    {
        if (row.Properties == 0)
        {
            NodeProperties[] properties = _properties ??= new NodeProperties[8];
            if (_propertyCount == properties.Length)
                Array.Resize(ref _properties, properties.Length * 2);

            _properties![_propertyCount] = default;
            row.Properties = ++_propertyCount;
        }

        return ref _properties![row.Properties - 1];
    }

    /// <summary>
    /// Empties the key cache, returning its tables to the shared pools, and keeps it for the next reader.
    /// </summary>
    private void ReleaseKeyCache() =>
        _keys?.Release();

    /// <summary>
    /// Gives an unpooled store that keeps the rows of one document a first row buffer allocated for it, when the
    /// document is large, so that the rows are kept where the parse writes them rather than moved to an exact array.
    /// </summary>
    /// <remarks>
    /// The buffer holds one row per line of the source and an eighth more, since a document of block collections holds
    /// about one node a line and a line rarely holds several, and at least one row per <see cref="SourceBytesPerRow" />
    /// source bytes, for a document written in flow style on few lines. A buffer shorter than
    /// <see cref="AllocatedRowBufferLength" /> rows is left to be rented as the parse needs it. The rows of a document
    /// that outgrows the buffer move to rented buffers, as a pooled store's do, and the buffer is left to the garbage
    /// collector. A new reader's store takes, rather than allocates, the buffer of the thread's previous reader when
    /// that buffer fits the estimate (see <see cref="TakeReaderRows" />).
    /// </remarks>
    /// <param name="takeEarlierReaderRows">
    /// Whether the store may take the row buffer of the thread's previous reader, as a new reader's store may.
    /// </param>
    private void ReserveRows(bool takeEarlierReaderRows)
    {
        long lines = _source.AsSpan(0, _sourceLength).Count((byte)'\n') + 1L;
        long estimate = Math.Max(lines + (lines >> 3), _sourceLength / SourceBytesPerRow);
        if (estimate < AllocatedRowBufferLength)
            return;

        _rows = (takeEarlierReaderRows ? TakeReaderRows(estimate) : null)
            ?? GC.AllocateUninitializedArray<YamlReaderRow>((int)Math.Min(estimate, Array.MaxLength));
        _rowsRented = false;
    }

    /// <summary>
    /// Moves the rows to a rented buffer twice the size and returns an outgrown rented one to the pool; the first
    /// buffer is sized for the rows a source of the store's length typically holds.
    /// </summary>
    private void GrowRows()
    {
        YamlReaderRow[] previous = _rows;
        int capacity = previous.Length == 0
            ? Math.Max(_sourceLength / SourceBytesPerRow, MinimumRowCapacity)
            : (int)Math.Min(previous.Length * 2L, Array.MaxLength);
        YamlReaderRow[] larger = ArrayPool<YamlReaderRow>.Shared.Rent(capacity);
        previous.AsSpan(0, _rowCount).CopyTo(larger);
        _rows = larger;
        if (_rowsRented)
            ArrayPool<YamlReaderRow>.Shared.Return(previous);

        _rowsRented = true;
    }

    /// <summary>
    /// Moves the decoded text to a rented buffer with room for at least the supplied number of further bytes, and
    /// returns the outgrown one to the pool.
    /// </summary>
    /// <param name="count">The number of bytes about to be appended.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowText(int count)
    {
        byte[] previous = _text;
        byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Max(Math.Max(previous.Length * 2, MinimumTextCapacity), _textLength + count));
        previous.AsSpan(0, _textLength).CopyTo(larger);
        _text = larger;
        if (previous.Length > 0)
            ArrayPool<byte>.Shared.Return(previous);
    }
}
