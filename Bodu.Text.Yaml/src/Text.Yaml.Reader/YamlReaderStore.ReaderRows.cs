// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlReaderStore.ReaderRows.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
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
/// gone. The thread also holds, for that store alone, the options it was read under and whether a reader of it has read
/// to the end, since only the store the thread holds can give its rows up; a store that gives them up keeps its options
/// in its row count, which counts no rows until it reads its source again, and its row buffer is
/// <see cref="s_rowsGivenUp" />. A store therefore holds nothing for the handoff, and costs what a store that is never
/// handed off costs.
/// </para>
/// </remarks>
internal sealed partial class YamlReaderStore
{
    /// <summary>The bits of a packed option that hold each value: the maximum depth, the specification version, and the duplicate-key and merge-key policies, from the lowest byte up.</summary>
    private const int PackedOptionMask = 0xFF;

    /// <summary>The largest merge-key policy value a store's row count can hold with the other options, which keeps the packed value non-negative.</summary>
    private const int PackedMergeLimit = 0x7F;

    /// <summary>The row buffer of a store that gave its rows up, a buffer of no rows distinct from every other, so that the store's rows tell it to read its source again.</summary>
    [SuppressMessage("Performance", "CA1825:Avoid zero-length array allocations", Justification = "The sentinel must be distinct from the shared empty array, which a store without rows holds.")]
    private static readonly YamlReaderRow[] s_rowsGivenUp = new YamlReaderRow[0];

    /// <summary>The store of the reader most recently made on this thread whose row buffer was allocated for it, held weakly; <see langword="null" /> until one is kept.</summary>
    [ThreadStatic]
    private static WeakReference<YamlReaderStore>? s_readerStore;

    /// <summary>The row buffer of that store, held weakly, which the next reader on this thread may take; <see langword="null" /> until one is kept.</summary>
    [ThreadStatic]
    private static WeakReference<YamlReaderRow[]>? s_readerRows;

    /// <summary>The options that store was read under, which it keeps in its row count should it give its rows up.</summary>
    [ThreadStatic]
    private static YamlReaderOptions s_readerOptions;

    /// <summary>Indicates whether a reader of that store, on this thread, has read to the end of its document, after which the store may give its row buffer up.</summary>
    [ThreadStatic]
    private static bool s_readerReadToEnd;

    /// <summary>
    /// Gets the row buffer of a reader's store, reading the store's source again first when the store gave its rows up
    /// to a later reader.
    /// </summary>
    /// <value>The row buffer, with the document root at index zero.</value>
    internal YamlReaderRow[] ReaderRows
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _rows != s_rowsGivenUp ? _rows : ReadRowsAgain();
    }

    /// <summary>
    /// Creates the store of a reader over a copy of its source, with a first row buffer for a large document: the one
    /// the thread's previous reader holds, when it fits the document, or one allocated for it.
    /// </summary>
    /// <param name="source">The UTF-8 source, which the store copies.</param>
    /// <returns>The store, holding its own copy of the source and no rows.</returns>
    internal static YamlReaderStore CreateForReader(ReadOnlySpan<byte> source)
    {
        var store = new YamlReaderStore(pooled: false);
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
    /// <param name="options">The options the store's source was read under.</param>
    internal static void KeepReaderRows(YamlReaderStore store, YamlReaderOptions options)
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

        s_readerOptions = options;
        s_readerReadToEnd = false;
    }

    /// <summary>
    /// Records that a reader of the store has read to the end of its document, so that a later reader on the thread may
    /// take the store's row buffer, when the store is the one the thread holds.
    /// </summary>
    internal void MarkReadToEnd()
    {
        // Only the store the thread holds, whose rows are long enough to be held, can give its rows up.
        if (_rows.Length >= AllocatedRowBufferLength && s_readerStore is { } kept && kept.TryGetTarget(out YamlReaderStore? store) && store == this)
            s_readerReadToEnd = true;
    }

    /// <summary>
    /// Packs the options a store's source was read under into a non-negative value, which the store keeps in its row
    /// count while it holds no rows.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <returns>The packed options; or <c>-1</c> when an option holds a value too large to pack.</returns>
    private static int PackReaderOptions(YamlReaderOptions options)
    {
        int version = (int)options.SpecVersion;
        int duplicates = (int)options.DuplicateKeyBehavior;
        int merge = (int)options.MergeKeyBehavior;
        if ((uint)version > PackedOptionMask || (uint)duplicates > PackedOptionMask || (uint)merge > PackedMergeLimit)
            return -1;

        // The effective depth is at most the implementation ceiling, which a byte holds.
        return options.EffectiveMaxDepth | (version << 8) | (duplicates << 16) | (merge << 24);
    }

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
            if (store._shared || !s_readerReadToEnd || !store.GiveRowsUp(s_readerOptions))
                return null;
        }

        keptRows.SetTarget([]);
        return rows;
    }

    /// <summary>
    /// Gives the store's row buffer up to a later reader, keeping the options its source was read under in its row
    /// count; the store reads its source again before its rows are next read.
    /// </summary>
    /// <param name="options">The options the store's source was read under.</param>
    /// <returns>
    /// <see langword="true" /> when the store gave its rows up; <see langword="false" /> when it keeps them, because
    /// its options cannot be packed.
    /// </returns>
    private bool GiveRowsUp(YamlReaderOptions options)
    {
        int packed = PackReaderOptions(options);
        if (packed < 0)
            return false;

        _rows = s_rowsGivenUp;
        _rowCount = packed;
        _rowsRented = false;
        return true;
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
        int packed = _rowCount;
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
        YamlParser.ParseDocument(
            this,
            (YamlSpecVersion)((packed >> 8) & PackedOptionMask),
            packed & PackedOptionMask,
            (YamlDuplicateKeyBehavior)((packed >> 16) & PackedOptionMask),
            (YamlMergeKeyBehavior)(packed >> 24));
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
        return _rows;
    }
}
