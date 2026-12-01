// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlReaderStore.ReaderRows.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Passes the row buffer that <see cref="ReserveRows" /> allocated for a <see cref="Utf8YamlReader" /> to the next such
/// reader on the same thread whose document it fits, since the reader has no disposal through which to hand the buffer
/// back.
/// </summary>
/// <remarks>
/// <para>
/// The next reader made on the thread takes the buffer when the buffer holds the rows its source is estimated to need,
/// and at most an eighth more, so that a reader keeps no more than a reader that allocates its own. When the earlier
/// reader's store is still reachable, it is marked as having given its rows up, and should the earlier reader be read
/// again, it reads its own copy of its source again, under the options it was made with, into a row buffer of its own,
/// which it never takes from another reader: the parse produces the same rows, decoded text and names for the same
/// source and options, so the earlier reader goes on exactly where it was. The decoded text and the names the earlier
/// reading left stay with the store, so that a span or string read from it before stays as it was. A store a document
/// views is never asked for its buffer.
/// </para>
/// <para>
/// The thread holds the earlier store and its row buffer weakly, so that neither outlives the readers that use them:
/// the buffer serves the next reader while the garbage collector has not reclaimed it, even once the earlier store is
/// gone.
/// </para>
/// </remarks>
internal sealed partial class YamlReaderStore
{
    /// <summary>The store of the reader most recently made on this thread whose row buffer was allocated for it, held weakly; <see langword="null" /> until one is kept.</summary>
    [ThreadStatic]
    private static WeakReference<YamlReaderStore>? s_readerStore;

    /// <summary>The row buffer of that store, held weakly, which the next reader on this thread may take; <see langword="null" /> until one is kept.</summary>
    [ThreadStatic]
    private static WeakReference<YamlReaderRow[]>? s_readerRows;

    /// <summary>The options a reader's store was read under, with which it reads its source again after giving its rows up.</summary>
    private YamlReaderOptions _readerOptions;

    /// <summary>Indicates whether the store gave its row buffer to a later reader, and must read its source again before its rows are read.</summary>
    private bool _rowsGivenUp;

    /// <summary>Indicates whether a reader of the store has read to the end of its document, after which the store may give its row buffer up.</summary>
    private bool _readToEnd;

    /// <summary>
    /// Gets the row buffer of a reader's store, reading the store's source again first when the store gave its rows up
    /// to a later reader.
    /// </summary>
    /// <value>The row buffer, with the document root at index zero.</value>
    internal YamlReaderRow[] ReaderRows
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _rowsGivenUp ? ReadRowsAgain() : _rows;
    }

    /// <summary>
    /// Creates the store of a reader over a copy of its source, with a first row buffer for a large document: the one
    /// the thread's previous reader holds, when it fits the document, or one allocated for it.
    /// </summary>
    /// <param name="source">The UTF-8 source, which the store copies.</param>
    /// <param name="options">The options the source is read under.</param>
    /// <returns>The store, holding its own copy of the source and no rows.</returns>
    internal static YamlReaderStore CreateForReader(ReadOnlySpan<byte> source, YamlReaderOptions options)
    {
        var store = new YamlReaderStore(pooled: false) { _readerOptions = options };
        byte[] buffer = GC.AllocateUninitializedArray<byte>(source.Length);
        source.CopyTo(buffer);
        store.SetSource(buffer, buffer.Length);
        store.ReserveRows(takeEarlierReaderRows: true);
        return store;
    }

    /// <summary>
    /// Records a reader's store, once its source is read and its buffers trimmed, as the thread's most recent, so that
    /// the next reader on the thread may take its row buffer, when the buffer is one allocated rather than rented.
    /// </summary>
    /// <param name="store">The store <see cref="CreateForReader" /> created, holding the rows of its source.</param>
    internal static void KeepReaderRows(YamlReaderStore store)
    {
        YamlReaderRow[] rows = store._rows;
        if (rows.Length < AllocatedRowBufferLength)
            return;

        if (s_readerStore is { } keptStore && s_readerRows is { } keptRows)
        {
            keptStore.SetTarget(store);
            keptRows.SetTarget(rows);
        }
        else
        {
            s_readerStore = new WeakReference<YamlReaderStore>(store);
            s_readerRows = new WeakReference<YamlReaderRow[]>(rows);
        }
    }

    /// <summary>
    /// Records that a reader of the store has read to the end of its document, so that a later reader on the thread may
    /// take the store's row buffer.
    /// </summary>
    internal void MarkReadToEnd() =>
        _readToEnd = true;

    /// <summary>
    /// Takes the row buffer the thread's previous reader holds, when it holds the estimated number of rows and at most
    /// an eighth more; the previous reader's store, when it is still reachable, gives it up once a reader of it has
    /// read to the end of its document and when no document views it, and otherwise keeps it.
    /// </summary>
    /// <param name="estimate">The number of rows the source of the reader being made is estimated to need.</param>
    /// <returns>The row buffer, or <see langword="null" /> when there is none to take.</returns>
    private static YamlReaderRow[]? TakeReaderRows(long estimate)
    {
        if (s_readerRows is not { } keptRows || !keptRows.TryGetTarget(out YamlReaderRow[]? rows)
            || rows.Length < estimate || rows.Length > estimate + (estimate >> 3))
        {
            return null;
        }

        // The store, when the garbage collector has not reclaimed it, gives the buffer up only once its reader has read
        // to the end, so that readers read in step never read their sources again, and never while a document views
        // it, which reads the buffer for as long as the document lives. The buffer is then taken once.
        if (s_readerStore!.TryGetTarget(out YamlReaderStore? store) && store._rows == rows)
        {
            if (store._shared || !store._readToEnd)
                return null;

            store.GiveRowsUp();
        }

        keptRows.SetTarget([]);
        return rows;
    }

    /// <summary>
    /// Gives the store's row buffer up to a later reader; the store reads its source again before its rows are next
    /// read.
    /// </summary>
    private void GiveRowsUp()
    {
        _rows = [];
        _rowsRented = false;
        _rowsGivenUp = true;
    }

    /// <summary>
    /// Reads the store's own copy of its source again, under the options it was first read under, into a new row
    /// buffer, after the store gave its rows up.
    /// </summary>
    /// <returns>The new row buffer.</returns>
    /// <remarks>
    /// The parse produces the same rows, decoded text, names and node properties for the same source and options, so
    /// that every row index and text span a reader of the store holds means what it meant before. The decoded text and
    /// the names are read into buffers of their own, which are then let go, and the store keeps those of the first
    /// reading, whose contents equal them, so that every span and name read before views what it viewed.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private YamlReaderRow[] ReadRowsAgain()
    {
        string[]? names = _names;
        int nameCount = _nameCount;
        byte[] text = _text;
        int textLength = _textLength;
        _rowCount = 0;
        _text = [];
        _textLength = 0;
        _names = null;
        _nameCount = 0;
        _propertyCount = 0;
        ReserveRows(takeEarlierReaderRows: false);
        YamlReaderOptions options = _readerOptions;
        YamlParser.ParseDocument(this, options.SpecVersion, options.EffectiveMaxDepth, options.DuplicateKeyBehavior, options.MergeKeyBehavior);
        Debug.Assert(_nameCount == nameCount, "A second reading of the same source reads the same names.");
        Debug.Assert(
            _text.AsSpan(0, _textLength).SequenceEqual(text.AsSpan(0, textLength)),
            "A second reading of the same source decodes the same text.");

        byte[] reread = _text;
        _text = text;
        _textLength = textLength;
        if (reread.Length > 0)
            ArrayPool<byte>.Shared.Return(reread);

        _names = names;
        _nameCount = nameCount;
        TrimRows();
        _rowsGivenUp = false;
        return _rows;
    }
}
