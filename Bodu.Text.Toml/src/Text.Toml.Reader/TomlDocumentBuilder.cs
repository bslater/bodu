// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// The authoritative TOML structural parser: consumes the source-order token stream of a <see cref="Utf8TomlReader" />
/// and materializes the document into a flat <see cref="TomlReaderRow" /> store, enforcing the specification's key,
/// value, table, and array-of-tables rules for the configured <see cref="TomlSpecVersion" />.
/// </summary>
/// <remarks>
/// <para>
/// The lexer owns lexical validation; this type owns everything structural: dotted-key semantics, table reopening,
/// implicit-versus-explicit table tracking, arrays of tables, duplicate definitions, inline-table closedness, and the
/// maximum nesting depth. The split means a structurally invalid document lexes cleanly and is rejected here, with the
/// error position taken from the offending token; an error about a key, such as a redefinition, is reported where the
/// key starts, although it is detected only once the key's value has been read.
/// </para>
/// <para>
/// TOML cannot be tokenized into tree order in a single forward pass, because out-of-line <c>[table]</c> and
/// <c>[[array-of-tables]]</c> headers contribute to structure defined elsewhere in the document. The builder therefore
/// appends rows in document order and links them by index, navigating to an already-recorded table to merge a later
/// out-of-line header into it. The finished row store (root at index 0) backs both random-access navigation in
/// <c>TomlDocument</c> and the depth-first cursor in <see cref="TomlDocumentReader" />.
/// </para>
/// <para>
/// A row holds its key as the span of the key's UTF-8 bytes, so keys are compared byte for byte and a build decodes no
/// key unless asked to. Every buffer of the store is rented from the shared pools: the rows, the decoded keys when they
/// are asked for, the decoded bytes of the keys spelled with escapes, the hashed key index of large tables, and where
/// each key starts when that is asked for. A consumer either takes the buffers it keeps, as a document does, or reads
/// them in place until it calls <see cref="Return" />, as the serializer's reader does; <see cref="Release" /> returns
/// to the pools whatever was not taken, so a build that fails leaves nothing behind.
/// </para>
/// <para>
/// A builder is used by one thread at a time. <see cref="Rent" /> takes the builder the calling thread last returned,
/// or a new one, and <see cref="Return" /> keeps it for that thread's next parse, so that the builder, its key cache
/// and its scratch buffers are allocated once per thread. A parse that starts while another holds the thread's builder,
/// such as one a converter runs while a document is being read, rents a builder of its own.
/// </para>
/// </remarks>
internal sealed partial class TomlDocumentBuilder
{
    /// <summary>The child count at which a table switches from walking its children to the hashed key index.</summary>
    /// <remarks>
    /// A small table walks its children, comparing a key with each child's by length first. A table that grows past
    /// this threshold indexes its keys, converting an otherwise O(n²) large-flat-table parse (a walk per inserted key)
    /// into O(n). The index is rented from the shared pool, so indexing allocates nothing in steady state.
    /// </remarks>
    private const int IndexThreshold = 32;

    /// <summary>The smallest row buffer the builder rents, enough for the root table and a few keys.</summary>
    private const int MinimumRowCapacity = 16;

    /// <summary>The largest number of rows the builder reserves from the source length alone; a larger document grows the store on demand.</summary>
    private const int MaximumRowEstimate = 1 << 17;

    /// <summary>The number of key segments the path stack starts with.</summary>
    private const int InitialSegmentCapacity = 16;

    /// <summary>The largest path stack, in segments, that a builder keeps for the next parse; a larger one, grown by an unusually long key, is dropped.</summary>
    private const int MaxRetainedSegmentCapacity = 1024;

    /// <summary>The builder the current thread last returned, kept for the thread's next parse; <see langword="null" /> while a parse on the thread holds it.</summary>
    [ThreadStatic]
    private static TomlDocumentBuilder? s_cached;

    /// <summary>The keys a build decodes, when it is asked to, and the keys a reader over the store decodes on demand, read through a cache so that a key the document repeats is held by one string; emptied by <see cref="Release" />.</summary>
    private readonly KeyStringCache _keys = new();

    /// <summary>The segments of the key paths being read, as a stack: an inner path read while an outer value is being materialized is pushed above the outer path and popped before the outer path is assigned.</summary>
    private KeySegment[] _segments = new KeySegment[InitialSegmentCapacity];

    /// <summary>The number of segments on <see cref="_segments" />.</summary>
    private int _segmentCount;

    /// <summary>The traversal stack a pooled <see cref="TomlDocumentReader" /> walks the store with, kept between reads.</summary>
    private TomlDocumentReader.Frame[]? _frames;

    /// <summary>The TOML specification version whose grammar features the lexer enforces.</summary>
    private TomlSpecVersion _specVersion;

    /// <summary>The maximum nesting depth of tables and arrays the builder will accept, clamped to <see cref="TomlLimits.AbsoluteMaxDepth" />.</summary>
    private int _maxDepth;

    /// <summary>The nesting depth of the container that the value being read belongs to, where the document root is zero and an array counts as a table does. It is used to enforce <see cref="_maxDepth" />.</summary>
    private int _depth;

    /// <summary>The row index of the table that bare key/value pairs are currently assigned to.</summary>
    private int _current;

    /// <summary>The flat row store, with the document root table at index 0, in a buffer rented from the shared pool; only the first <see cref="_rowCount" /> rows are in use.</summary>
    private TomlReaderRow[] _rows = [];

    /// <summary>The number of rows appended to <see cref="_rows" />.</summary>
    private int _rowCount;

    /// <summary>The decoded key of each row, indexed by row and <see langword="null" /> for a row no key names, in a buffer rented from the shared pool, while the build is asked to decode keys; otherwise <see langword="null" />.</summary>
    private string?[]? _keyStrings;

    /// <summary>The UTF-8 bytes of the decoded text of every key spelled with escapes, end to end, in a buffer rented from the shared pool; <see langword="null" /> until the first such key.</summary>
    private byte[]? _escapedKeys;

    /// <summary>The number of bytes at the start of <see cref="_escapedKeys" /> in use.</summary>
    private int _escapedKeyCount;

    /// <summary>The hashed key index of the tables that crossed <see cref="IndexThreshold" />.</summary>
    private TomlKeyIndex _index;

    /// <summary>Where the key that names each row starts, indexed by row and <c>-1</c> for a row no key names, in a buffer rented from the shared pool, while the build is asked to record it; otherwise <see langword="null" />.</summary>
    private int[]? _keyOffsets;

    /// <summary>The number of entries at the start of <see cref="_keyOffsets" /> in use; a row at or past it was not named by a key.</summary>
    private int _keyOffsetCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocumentBuilder" /> class.
    /// </summary>
    /// <param name="specVersion">The specification version whose grammar to enforce.</param>
    /// <param name="maxDepth">The maximum nesting depth of tables and arrays to accept.</param>
    /// <remarks>
    /// The effective depth is clamped to <see cref="TomlLimits.AbsoluteMaxDepth" /> so that an unbounded configured
    /// value cannot drive the parser into a <see cref="StackOverflowException" />.
    /// </remarks>
    internal TomlDocumentBuilder(TomlSpecVersion specVersion, int maxDepth)
    {
        Configure(specVersion, maxDepth);
    }

    /// <summary>
    /// Gets the rows of the last build, in the rented buffer; only the first <see cref="RowCount" /> are in use.
    /// </summary>
    /// <value>The row store, owned by the builder until <see cref="TakeStore" /> or <see cref="Release" />.</value>
    internal TomlReaderRow[] Rows => _rows;

    /// <summary>
    /// Gets the number of rows of the last build.
    /// </summary>
    /// <value>The row count.</value>
    internal int RowCount => _rowCount;

    /// <summary>
    /// Gets the decoded key of each row of the last build, when it was asked to decode keys.
    /// </summary>
    /// <value>The decoded keys, indexed by row, or <see langword="null" />.</value>
    internal string?[]? KeyStrings => _keyStrings;

    /// <summary>
    /// Gets the store of the decoded bytes of the keys spelled with escapes, which the rows of such keys refer to.
    /// </summary>
    /// <value>The store, or <see langword="null" /> when no key was spelled with escapes.</value>
    internal byte[]? EscapedKeys => _escapedKeys;

    /// <summary>
    /// Gets the number of bytes of <see cref="EscapedKeys" /> in use.
    /// </summary>
    /// <value>The byte count, which is zero when no key was spelled with escapes.</value>
    internal int EscapedKeyCount => _escapedKeyCount;

    /// <summary>
    /// Gets where the key that names each row starts, when the last build was asked to record it.
    /// </summary>
    /// <value>
    /// The byte offset of each row's key, the first segment of a dotted key, indexed by row and <c>-1</c> for a row no
    /// key names, of which the first <see cref="KeyOffsetCount" /> are in use; or <see langword="null" />.
    /// </value>
    internal int[]? KeyOffsets => _keyOffsets;

    /// <summary>
    /// Gets the number of entries of <see cref="KeyOffsets" /> in use.
    /// </summary>
    /// <value>The entry count; a row at or past it was not named by a key.</value>
    internal int KeyOffsetCount => _keyOffsetCount;

    /// <summary>
    /// Gets the cache through which the keys of the store are decoded.
    /// </summary>
    /// <value>The key cache, emptied by <see cref="Release" />.</value>
    internal KeyStringCache Keys => _keys;

    /// <summary>
    /// Takes the builder the calling thread last returned, or creates one, configured for a parse.
    /// </summary>
    /// <param name="specVersion">The specification version whose grammar to enforce.</param>
    /// <param name="maxDepth">The maximum nesting depth of tables and arrays to accept.</param>
    /// <returns>A builder the caller holds until it calls <see cref="Return" />.</returns>
    internal static TomlDocumentBuilder Rent(TomlSpecVersion specVersion, int maxDepth)
    {
        TomlDocumentBuilder? builder = s_cached;
        if (builder is null)
            return new TomlDocumentBuilder(specVersion, maxDepth);

        // While the builder is held, a parse that starts on this thread finds no builder kept and creates its own.
        s_cached = null;
        builder.Configure(specVersion, maxDepth);
        return builder;
    }

    /// <summary>
    /// Parses the supplied UTF-8 TOML source and returns a copy of the flat row store, with the root table at index 0.
    /// </summary>
    /// <param name="source">The UTF-8 TOML source bytes.</param>
    /// <param name="recordKeyOffsets">
    /// <see langword="true" /> to record where the key that names each row starts.
    /// </param>
    /// <returns>The rows describing the document, exactly as long as the number of rows.</returns>
    /// <exception cref="TomlFormatException">Thrown when the source is not valid TOML.</exception>
    /// <remarks>
    /// The rented buffers go back to the pools whether or not the parse succeeds. The rows refer to the keys spelled
    /// with escapes by offsets into a store this method does not return.
    /// </remarks>
    internal TomlReaderRow[] Parse(ReadOnlySpan<byte> source, bool recordKeyOffsets = false)
    {
        try
        {
            Build(source, decodeKeys: false, recordKeyOffsets);
            return _rows.AsSpan(0, _rowCount).ToArray();
        }
        finally
        {
            Release();
        }
    }

    /// <summary>
    /// Parses the supplied UTF-8 TOML source into the builder's rented row store, with the root table at index 0.
    /// </summary>
    /// <param name="source">The UTF-8 TOML source bytes, which the rows refer to by offset.</param>
    /// <param name="decodeKeys">
    /// <see langword="true" /> to decode the key of every row, read back from <see cref="KeyStrings" />.
    /// </param>
    /// <param name="recordKeyOffsets">
    /// <see langword="true" /> to record where the key that names each row starts, read back from
    /// <see cref="KeyOffsets" />.
    /// </param>
    /// <param name="recordComments">
    /// <see langword="true" /> to record the comments and the row each belongs to, read back from
    /// <see cref="Comments" />.
    /// </param>
    /// <exception cref="TomlFormatException">Thrown when the source is not valid TOML.</exception>
    /// <remarks>
    /// The rows accumulate in a buffer rented from the shared pool, pre-sized from the source length. On failure every
    /// rented buffer goes back to the pool before the exception propagates. Keys are decoded, when asked for, through a
    /// cache, so each distinct key is decoded once and the rows a repeated key names share its string; where the keys
    /// start is recorded apart from the rows and only on request, since only a consumer that reports an error about a
    /// key needs it.
    /// </remarks>
    internal void Build(ReadOnlySpan<byte> source, bool decodeKeys, bool recordKeyOffsets, bool recordComments = false)
    {
        Release();

        try
        {
            EnsureRowCapacity(EstimateRowCapacity(source.Length));
            if (decodeKeys)
                _keyStrings = ArrayPool<string?>.Shared.Rent(_rows.Length);

            if (recordKeyOffsets)
                _keyOffsets = ArrayPool<int>.Shared.Rent(_rows.Length);

            if (recordComments)
                _comments = [];

            // The row of the value or header read last, and the first of the comments that wait for the next, for the
            // comments of the document's own lines.
            int previous = -1;
            int waiting = -1;
            _current = NewTable(0, 0);

            var lexer = new Utf8TomlReader(source, new TomlReaderOptions { SpecVersion = _specVersion, MaxDepth = _maxDepth });
            while (lexer.Read())
            {
                switch (lexer.TokenType)
                {
                    case TomlTokenType.Comment:
                        if (_comments is not null)
                            RecordComment(ref lexer, previous, ref waiting);

                        break;

                    case TomlTokenType.TableHeader:
                    case TomlTokenType.ArrayTableHeader:
                    {
                        bool isArrayTable = lexer.TokenType == TomlTokenType.ArrayTableHeader;
                        int path = ReadHeaderPath(ref lexer, out int keyOffset);
                        if (waiting >= 0)
                            FindSection(source);

                        if (isArrayTable)
                            DefineArrayTable(path, keyOffset, ref lexer);
                        else
                            DefineStandardTable(path, keyOffset, ref lexer);

                        if (_comments is not null)
                            EnterSection(path, ref waiting, previous, source);

                        _segmentCount = path;
                        previous = _current;
                        break;
                    }

                    case TomlTokenType.Key:
                    default:
                    {
                        int value = ReadKeyValue(_current, ref lexer);
                        if (waiting >= 0)
                            AssignMemberComments(ref waiting, isFirst: previous < 0, value, source);

                        previous = value;
                        break;
                    }
                }
            }

            if (waiting >= 0)
                AssignLastComments(waiting, isFirst: previous < 0, source);
        }
        catch
        {
            Release();
            throw;
        }
    }

    /// <summary>
    /// Takes the rented buffers of the last build that a document keeps, leaving the builder without them.
    /// </summary>
    /// <param name="rows">
    /// When this method returns, the rows, of which the first <paramref name="rowCount" /> are in use.
    /// </param>
    /// <param name="rowCount">When this method returns, the number of rows.</param>
    /// <param name="keyStrings">
    /// When this method returns, the decoded keys, or <see langword="null" /> when the build did not decode them.
    /// </param>
    /// <param name="escapedKeys">
    /// When this method returns, the store of the decoded bytes of the keys spelled with escapes, or
    /// <see langword="null" />.
    /// </param>
    /// <param name="escapedKeyCount">
    /// When this method returns, the number of bytes of <paramref name="escapedKeys" /> in use.
    /// </param>
    /// <param name="index">When this method returns, the hashed key index of the large tables.</param>
    /// <remarks>
    /// The caller returns each buffer to the shared pool it was rented from: <see cref="ArrayPool{T}.Shared" /> of its
    /// element type, the decoded keys cleared first, and the index through <see cref="TomlKeyIndex.Release" />.
    /// </remarks>
    internal void TakeStore(out TomlReaderRow[] rows, out int rowCount, out string?[]? keyStrings, out byte[]? escapedKeys, out int escapedKeyCount, out TomlKeyIndex index)
    {
        rows = _rows;
        rowCount = _rowCount;
        keyStrings = _keyStrings;
        escapedKeys = _escapedKeys;
        escapedKeyCount = _escapedKeyCount;
        index = _index;

        _rows = [];
        _rowCount = 0;
        _keyStrings = null;
        _escapedKeys = null;
        _escapedKeyCount = 0;
        _index = default;
    }

    /// <summary>
    /// Takes the traversal stack a pooled <see cref="TomlDocumentReader" /> walks the store with.
    /// </summary>
    /// <returns>The stack kept from an earlier read, or a new one.</returns>
    internal TomlDocumentReader.Frame[] TakeFrames()
    {
        TomlDocumentReader.Frame[] frames = _frames ?? new TomlDocumentReader.Frame[TomlDocumentReader.InitialStackDepth];
        _frames = null;
        return frames;
    }

    /// <summary>
    /// Keeps the traversal stack a pooled <see cref="TomlDocumentReader" /> walked the store with, for the next read.
    /// </summary>
    /// <param name="frames">The stack, possibly grown by the read.</param>
    internal void ReturnFrames(TomlDocumentReader.Frame[] frames) =>
        _frames = frames;

    /// <summary>
    /// Returns every rented buffer the builder still holds to the shared pools and resets the parse state.
    /// </summary>
    /// <remarks>
    /// The decoded keys are cleared before they go back, so the pool holds no reference to a key, and so are the
    /// decoded bytes of the keys spelled with escapes; the rows hold no reference and are returned as they are. The
    /// builder can be used again afterwards. Releasing a builder that holds nothing has no effect.
    /// </remarks>
    internal void Release()
    {
        if (_rows.Length != 0)
            ArrayPool<TomlReaderRow>.Shared.Return(_rows);

        if (_keyStrings is { } keyStrings)
        {
            keyStrings.AsSpan(0, _rowCount).Clear();
            ArrayPool<string?>.Shared.Return(keyStrings);
        }

        if (_escapedKeys is { } escapedKeys)
        {
            escapedKeys.AsSpan(0, _escapedKeyCount).Clear();
            ArrayPool<byte>.Shared.Return(escapedKeys);
        }

        if (_keyOffsets is { } keyOffsets)
            ArrayPool<int>.Shared.Return(keyOffsets);

        _index.Release();
        _keys.Release();

        _rows = [];
        _rowCount = 0;
        _keyStrings = null;
        _escapedKeys = null;
        _escapedKeyCount = 0;
        _keyOffsets = null;
        _keyOffsetCount = 0;
        _comments = null;
        _header.Clear();
        _segmentCount = 0;
        _depth = 0;
        _current = 0;
    }

    /// <summary>
    /// Releases the builder's rented buffers and keeps the builder for the calling thread's next parse.
    /// </summary>
    /// <remarks>
    /// The caller must not use the builder, or any buffer it did not take from it, afterwards.
    /// </remarks>
    internal void Return()
    {
        Release();
        if (_segments.Length > MaxRetainedSegmentCapacity)
            _segments = new KeySegment[InitialSegmentCapacity];

        s_cached = this;
    }

    /// <summary>
    /// Estimates the number of rows a document of the supplied byte length will produce, used to size the row store so
    /// it grows without repeated doubling for typical documents.
    /// </summary>
    /// <param name="sourceLength">The UTF-8 source length in bytes.</param>
    /// <returns>The initial row-store capacity.</returns>
    /// <remarks>
    /// <para>
    /// Typical TOML produces one row per twelve to twenty bytes of key/value text, and a document of tables of short
    /// values, as a serializer writes, about one per thirteen. The estimate allows one per twelve, so that such a
    /// document's store is reserved whole: growing a large store copies every row already in it, which for a store of a
    /// megabyte of rows costs as much as reading a tenth of the document.
    /// </para>
    /// <para>
    /// The estimate is clamped to a ceiling of <see cref="MaximumRowEstimate" /> rows, so a large but sparse document -
    /// for example one dominated by long string values - cannot over-reserve the store without bound; such a document
    /// simply grows it on demand instead.
    /// </para>
    /// </remarks>
    internal static int EstimateRowCapacity(int sourceLength) =>
        Math.Clamp(sourceLength / 12, MinimumRowCapacity, MaximumRowEstimate);

    /// <summary>
    /// Sets the grammar and the depth bound the next parse enforces.
    /// </summary>
    /// <param name="specVersion">The specification version whose grammar to enforce.</param>
    /// <param name="maxDepth">The maximum nesting depth of tables and arrays to accept.</param>
    private void Configure(TomlSpecVersion specVersion, int maxDepth)
    {
        _specVersion = specVersion;
        _maxDepth = Math.Min(maxDepth, TomlLimits.AbsoluteMaxDepth);
    }

    /// <summary>
    /// Reads the key segments of a header whose <see cref="TomlTokenType.TableHeader" /> or
    /// <see cref="TomlTokenType.ArrayTableHeader" /> token is current.
    /// </summary>
    /// <param name="lexer">The lexer to read from.</param>
    /// <param name="keyOffset">When this method returns, the byte offset at which the header's key starts.</param>
    /// <returns>
    /// The position on the segment stack of the path's first segment; the path runs to the top of the stack.
    /// </returns>
    private int ReadHeaderPath(ref Utf8TomlReader lexer, out int keyOffset)
    {
        _ = lexer.Read();
        keyOffset = lexer.TokenStartIndex;
        return ReadKeyPath(ref lexer);
    }

    /// <summary>
    /// Reads the remaining segments of a dotted key path whose first <see cref="TomlTokenType.Key" /> token is current,
    /// pushing them onto the segment stack.
    /// </summary>
    /// <param name="lexer">The lexer to read from.</param>
    /// <returns>
    /// The position on the segment stack of the path's first segment; the path runs to the top of the stack.
    /// </returns>
    /// <remarks>
    /// The caller consumes the path and then pops it by restoring the stack's count to the returned position. A path
    /// read while the value of an outer key is being materialized is pushed above the outer path, so the outer path is
    /// intact when it is assigned.
    /// </remarks>
    private int ReadKeyPath(ref Utf8TomlReader lexer)
    {
        int first = _segmentCount;
        PushSegment(ref lexer);
        while (!lexer.IsFinalKeySegment)
        {
            _ = lexer.Read();
            PushSegment(ref lexer);
        }

        return first;
    }

    /// <summary>
    /// Pushes the key segment whose <see cref="TomlTokenType.Key" /> token is current onto the segment stack.
    /// </summary>
    /// <param name="lexer">The lexer positioned on the key segment.</param>
    /// <remarks>
    /// A segment without escapes is its bytes in the source. A segment spelled with escapes is decoded, and the UTF-8
    /// bytes of its text are appended to the store of escaped keys, so that every key is compared by bytes that are the
    /// UTF-8 encoding of its text.
    /// </remarks>
    private void PushSegment(ref Utf8TomlReader lexer)
    {
        KeySegment segment = lexer.HasEscapes
            ? StoreEscapedKey(lexer.ValueSpan)
            : new KeySegment(lexer.ValueStart, lexer.ValueLength);

        if (_segmentCount == _segments.Length)
            Array.Resize(ref _segments, _segments.Length * 2);

        _segments[_segmentCount++] = segment;
    }

    /// <summary>
    /// Decodes a key spelled with escapes and appends the UTF-8 bytes of its text to the store of escaped keys.
    /// </summary>
    /// <param name="content">The key's content bytes, validated by the lexer.</param>
    /// <returns>The segment naming the bytes appended to the store.</returns>
    private KeySegment StoreEscapedKey(ReadOnlySpan<byte> content)
    {
        string text = Utf8TomlReader.DecodeEscapedString(content);
        int byteCount = Encoding.UTF8.GetByteCount(text);
        int start = _escapedKeyCount;
        if (_escapedKeys is null || start + byteCount > _escapedKeys.Length)
        {
            byte[] larger = ArrayPool<byte>.Shared.Rent(Math.Max(start + byteCount, Math.Max((_escapedKeys?.Length ?? 0) * 2, 256)));
            if (_escapedKeys is { } previous)
            {
                previous.AsSpan(0, start).CopyTo(larger);
                previous.AsSpan(0, start).Clear();
                ArrayPool<byte>.Shared.Return(previous);
            }

            _escapedKeys = larger;
        }

        _escapedKeyCount = start + Encoding.UTF8.GetBytes(text, _escapedKeys.AsSpan(start));
        return new KeySegment(start, TomlReaderRow.PackKeyLength(byteCount, escaped: true));
    }

    /// <summary>
    /// Returns the UTF-8 bytes of a key segment.
    /// </summary>
    /// <param name="segment">The segment.</param>
    /// <param name="source">The source being parsed.</param>
    /// <returns>The segment's bytes, in the source or in the store of escaped keys.</returns>
    private ReadOnlySpan<byte> KeyBytes(KeySegment segment, ReadOnlySpan<byte> source) =>
        TomlReaderRow.GetKey(segment.Start, segment.Length, source, _escapedKeys);

    /// <summary>
    /// Reads the next value from the lexer, materializing arrays and inline tables recursively.
    /// </summary>
    /// <param name="lexer">The lexer to read from, positioned before the value's first token.</param>
    /// <returns>The row index of the materialized value.</returns>
    private int ReadValue(ref Utf8TomlReader lexer)
    {
        _ = lexer.Read();
        return ReadValueAtCurrent(ref lexer);
    }

    /// <summary>
    /// Materializes the value whose first token is current: a scalar, an array, or an inline table.
    /// </summary>
    /// <param name="lexer">The lexer positioned on the value's first token.</param>
    /// <returns>The row index of the materialized value.</returns>
    /// <remarks>
    /// A scalar, the commonest value, is written by the caller itself; only an array or an inline table enters
    /// <see cref="ReadContainer" />, whose frame holds what reading a container needs and is cleared on every entry.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ReadValueAtCurrent(ref Utf8TomlReader lexer) =>
        lexer.TokenType is TomlTokenType.StartArray or TomlTokenType.StartInlineTable ? ReadContainer(ref lexer) : AddScalarRow(ref lexer);

    /// <summary>
    /// Materializes the array or the inline table whose start token is current, and every value in it.
    /// </summary>
    /// <param name="lexer">The lexer positioned on the container's start token.</param>
    /// <returns>The row index of the materialized container.</returns>
    private int ReadContainer(ref Utf8TomlReader lexer)
    {
        switch (lexer.TokenType)
        {
            case TomlTokenType.StartArray:
            {
                EnterDepth(ref lexer);
                int array = NewArray(lexer.TokenStartIndex);
                int waiting = -1;
                while (true)
                {
                    _ = lexer.Read();
                    if (lexer.TokenType == TomlTokenType.Comment)
                    {
                        if (_comments is not null)
                            RecordComment(ref lexer, _rows[array].LastChild, ref waiting);

                        continue;
                    }

                    if (lexer.TokenType == TomlTokenType.EndArray)
                        break;

                    int element = ReadValueAtCurrent(ref lexer);
                    Link(array, element, default, keyed: false, -1, lexer.Source);
                    if (waiting >= 0)
                        AssignComments(ref waiting, element, TomlCommentPlace.Leading);
                }

                if (waiting >= 0)
                    AssignComments(ref waiting, array, TomlCommentPlace.Trailing);

                LeaveDepth();
                return array;
            }

            default:
            {
                EnterDepth(ref lexer);
                int table = NewTable(lexer.TokenStartIndex, _depth);
                int previous = -1;
                int waiting = -1;
                while (true)
                {
                    _ = lexer.Read();
                    if (lexer.TokenType == TomlTokenType.Comment)
                    {
                        if (_comments is not null)
                            RecordComment(ref lexer, previous, ref waiting);

                        continue;
                    }

                    if (lexer.TokenType == TomlTokenType.EndInlineTable)
                        break;

                    previous = ReadKeyValue(table, ref lexer);
                    if (waiting >= 0)
                        AssignComments(ref waiting, previous, TomlCommentPlace.Leading);
                }

                if (waiting >= 0)
                    AssignComments(ref waiting, table, TomlCommentPlace.Trailing);

                AddFlag(table, TomlReaderRowFlags.Inline);
                LeaveDepth();
                return table;
            }
        }
    }

    /// <summary>
    /// Creates the row the store holds for the scalar whose token is current - its kind, its token type, its packed
    /// value, and where it begins - in the supplied location.
    /// </summary>
    /// <param name="lexer">The lexer positioned on a scalar token.</param>
    /// <param name="row">The location that receives the scalar's row, linked to no parent and named by no key.</param>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a scalar, which reads as a local time.
    /// </exception>
    /// <remarks>
    /// <para>
    /// This is the one place a scalar token becomes a row, so a row the serializer creates to read a value without
    /// building the store holds exactly what the store's row for the same token would.
    /// </para>
    /// <para>
    /// The row is written where it is kept rather than returned, and the method is inlined into its callers, so that
    /// the build writes each scalar's row straight into the store, without a call or a copy of the row.
    /// </para>
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CreateScalarRow(ref Utf8TomlReader lexer, out TomlReaderRow row)
    {
        long bits;
        short offsetMinutes = 0;
        switch (lexer.TokenType)
        {
            case TomlTokenType.String:
                bits = TomlReaderRow.PackStringSpan(lexer.ValueStart, lexer.ValueLength, lexer.HasEscapes);
                break;

            case TomlTokenType.Integer:
                bits = lexer.GetInt64();
                break;

            case TomlTokenType.Float:
                bits = BitConverter.DoubleToInt64Bits(lexer.GetDouble());
                break;

            case TomlTokenType.Boolean:
                bits = lexer.GetBoolean() ? 1L : 0L;
                break;

            case TomlTokenType.OffsetDateTime:
            {
                DateTimeOffset dateTimeOffset = lexer.GetDateTimeOffset();
                bits = dateTimeOffset.Ticks;
                offsetMinutes = (short)(dateTimeOffset.Offset.Ticks / TimeSpan.TicksPerMinute);
                break;
            }

            case TomlTokenType.LocalDateTime:
                bits = lexer.GetDateTime().Ticks;
                break;

            case TomlTokenType.LocalDate:
                bits = lexer.GetDateOnly().DayNumber;
                break;

            case TomlTokenType.LocalTime:
            default:
                // Any other token is read as a local time, which throws, so a row made here is always a scalar's.
                bits = lexer.GetTimeOnly().Ticks;
                break;
        }

        // A scalar's payload shares its bytes with a container's child links, so only the scalar's own fields are set,
        // and every other field is zero. The row is assigned whole, so nothing a previous user of a rented store left
        // in the location survives.
        row = new TomlReaderRow
        {
            Kind = TomlReaderNodeKind.Scalar,
            TokenType = lexer.TokenType,
            ScalarBits = bits,
            ScalarOffsetMinutes = offsetMinutes,
            Offset = lexer.TokenStartIndex,
            NextSibling = -1,
        };
    }

    /// <summary>
    /// Records entry into a nested array or inline table and enforces the maximum nesting depth.
    /// </summary>
    /// <param name="lexer">The lexer whose current token supplies the error position.</param>
    /// <exception cref="TomlFormatException">Thrown when the nesting depth exceeds the configured maximum.</exception>
    private void EnterDepth(ref Utf8TomlReader lexer)
    {
        _depth++;
        if (_depth > _maxDepth)
            throw lexer.TokenError(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Format_Invalid_TomlNestingTooDeep, _maxDepth));
    }

    /// <summary>
    /// Records exit from a nested array or inline table.
    /// </summary>
    private void LeaveDepth() => _depth--;

    /// <summary>
    /// Defines a standard table at the path on the segment stack and makes it the current table.
    /// </summary>
    /// <param name="path">The position on the segment stack of the table key path's first segment.</param>
    /// <param name="keyOffset">The byte offset at which the header's key starts.</param>
    /// <param name="lexer">The lexer whose current token supplies error positions.</param>
    private void DefineStandardTable(int path, int keyOffset, ref Utf8TomlReader lexer)
    {
        int last = _segmentCount - 1;
        int table = 0;
        for (int i = path; i < last; i++)
            table = WalkHeaderSegment(table, _segments[i], keyOffset, ref lexer);

        KeySegment key = _segments[last];
        int existing = FindChild(table, key, lexer.Source);
        if (existing >= 0)
        {
            if (_rows[existing].Kind != TomlReaderNodeKind.Table)
                throw lexer.TokenError(TomlResourceStrings.Format_Invalid_TomlDuplicateTable);
            if (HasFlag(existing, TomlReaderRowFlags.Inline))
                throw lexer.TokenError(TomlResourceStrings.Format_Invalid_TomlExtendInlineTable);
            if (HasFlag(existing, TomlReaderRowFlags.HeaderDefined) || HasFlag(existing, TomlReaderRowFlags.Dotted))
                throw lexer.TokenError(TomlResourceStrings.Format_Invalid_TomlDuplicateTable);

            RemoveFlag(existing, TomlReaderRowFlags.ImplicitSuper);
            AddFlag(existing, TomlReaderRowFlags.HeaderDefined);
            _current = existing;
            return;
        }

        int created = CreateChildTable(table, ref lexer);
        Link(table, created, key, keyed: true, keyOffset, lexer.Source);
        AddFlag(created, TomlReaderRowFlags.HeaderDefined);
        _current = created;
    }

    /// <summary>
    /// Defines (or appends to) an array of tables at the path on the segment stack and makes the new element the
    /// current table.
    /// </summary>
    /// <param name="path">The position on the segment stack of the array key path's first segment.</param>
    /// <param name="keyOffset">The byte offset at which the header's key starts.</param>
    /// <param name="lexer">The lexer whose current token supplies error positions.</param>
    private void DefineArrayTable(int path, int keyOffset, ref Utf8TomlReader lexer)
    {
        int last = _segmentCount - 1;
        int table = 0;
        for (int i = path; i < last; i++)
            table = WalkHeaderSegment(table, _segments[i], keyOffset, ref lexer);

        KeySegment key = _segments[last];
        int array;
        int existing = FindChild(table, key, lexer.Source);
        if (existing >= 0)
        {
            if (_rows[existing].Kind != TomlReaderNodeKind.Array || !HasFlag(existing, TomlReaderRowFlags.TableArray))
            {
                throw lexer.TokenError(_rows[existing].Kind == TomlReaderNodeKind.Array
                    ? TomlResourceStrings.Format_Invalid_TomlAppendToStaticArray
                    : TomlResourceStrings.Format_Invalid_TomlArrayTableConflict);
            }

            array = existing;
        }
        else
        {
            array = NewArray(lexer.TokenStartIndex);
            AddFlag(array, TomlReaderRowFlags.TableArray);
            Link(table, array, key, keyed: true, keyOffset, lexer.Source);
        }

        // The array is a level of its own between its parent and its elements.
        int element = CreateChildTable(table, ref lexer, levels: 2);
        Link(array, element, default, keyed: false, -1, lexer.Source);
        _current = element;
    }

    /// <summary>
    /// Walks (creating if necessary) a single super-table segment of a table header path.
    /// </summary>
    /// <param name="table">The row index of the table to walk from.</param>
    /// <param name="key">The segment key.</param>
    /// <param name="keyOffset">The byte offset at which the header's key starts.</param>
    /// <param name="lexer">The lexer whose current token supplies error positions.</param>
    /// <returns>The row index of the table for the segment.</returns>
    private int WalkHeaderSegment(int table, KeySegment key, int keyOffset, ref Utf8TomlReader lexer)
    {
        if (HasFlag(table, TomlReaderRowFlags.Inline))
            throw lexer.TokenError(TomlResourceStrings.Format_Invalid_TomlExtendInlineTable);

        int existing = FindChild(table, key, lexer.Source);
        if (existing >= 0)
        {
            if (_rows[existing].Kind == TomlReaderNodeKind.Table)
            {
                if (HasFlag(existing, TomlReaderRowFlags.Inline))
                    throw lexer.TokenError(TomlResourceStrings.Format_Invalid_TomlExtendInlineTable);

                return existing;
            }

            if (_rows[existing].Kind == TomlReaderNodeKind.Array && HasFlag(existing, TomlReaderRowFlags.TableArray) && _rows[existing].ChildCount > 0)
                return _rows[existing].LastChild;

            throw lexer.TokenError(TomlResourceStrings.Format_Invalid_TomlDuplicateTable);
        }

        int created = CreateChildTable(table, ref lexer);
        Link(table, created, key, keyed: true, keyOffset, lexer.Source);
        AddFlag(created, TomlReaderRowFlags.ImplicitSuper);
        return created;
    }

    /// <summary>
    /// Creates a table beneath <paramref name="parent" />, enforcing the maximum nesting depth.
    /// </summary>
    /// <param name="parent">The row index of the table the child will be added under.</param>
    /// <param name="lexer">The lexer whose current token supplies error positions.</param>
    /// <param name="levels">
    /// The number of levels the child lies beneath the parent: one, or two for an element of an array of tables.
    /// </param>
    /// <returns>The row index of the created table.</returns>
    /// <exception cref="TomlFormatException">
    /// Thrown when the child would exceed the configured maximum depth.
    /// </exception>
    private int CreateChildTable(int parent, ref Utf8TomlReader lexer, int levels = 1)
    {
        int depth = _rows[parent].Depth + levels;
        if (depth > _maxDepth)
            throw lexer.TokenError(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Format_Invalid_TomlNestingTooDeep, _maxDepth));

        return NewTable(lexer.TokenStartIndex, depth);
    }

    /// <summary>
    /// Reads a key/value pair and assigns it under <paramref name="target" />.
    /// </summary>
    /// <param name="target">The row index of the table receiving the assignment.</param>
    /// <param name="lexer">The lexer, positioned on the pair's first key token.</param>
    /// <returns>The row index of the pair's value.</returns>
    /// <remarks>
    /// <para>
    /// The key can be assigned only once its value has been read, so its start is recorded first: an error about the
    /// key is then reported where the key starts, not at the value the lexer has moved on to.
    /// </para>
    /// <para>
    /// The commonest key, of one segment without escapes, is held where it is read rather than pushed onto the stack of
    /// key segments, and assigned as <see cref="AssignKeyValue" /> assigns a path of one segment: its value is read,
    /// the key is looked for among the target's children, and the value is linked under it.
    /// </para>
    /// </remarks>
    private int ReadKeyValue(int target, ref Utf8TomlReader lexer)
    {
        var keyStart = new KeyStart(lexer.LineNumber, lexer.ColumnNumber, lexer.TokenStartIndex);
        if (lexer.IsFinalKeySegment && !lexer.HasEscapes)
        {
            var key = new KeySegment(lexer.ValueStart, lexer.ValueLength);
            int single = ReadMemberValue(target, segments: 1, ref lexer);
            if (FindChild(target, key, lexer.Source) >= 0)
                throw keyStart.Error(TomlResourceStrings.Format_Invalid_TomlDuplicateKey);

            Link(target, single, key, keyed: true, keyStart.Offset, lexer.Source);
            return single;
        }

        int path = ReadKeyPath(ref lexer);
        int end = _segmentCount;
        int value = ReadMemberValue(target, end - path, ref lexer);
        AssignKeyValue(target, path, end, value, keyStart, ref lexer);
        _segmentCount = path;
        return value;
    }

    /// <summary>
    /// Reads the value of a key/value pair, counting its nesting from the table that will hold it, which the tables of
    /// a header path and of a dotted key lie above.
    /// </summary>
    /// <param name="target">The row index of the table receiving the assignment.</param>
    /// <param name="segments">The number of segments in the pair's key, all but the last of which name a table.</param>
    /// <param name="lexer">The lexer to read from, positioned before the value's first token.</param>
    /// <returns>The row index of the materialized value.</returns>
    private int ReadMemberValue(int target, int segments, ref Utf8TomlReader lexer)
    {
        int outer = _depth;
        _depth = _rows[target].Depth + segments - 1;
        int value = ReadValue(ref lexer);
        _depth = outer;
        return value;
    }

    /// <summary>
    /// Assigns a key/value pair under <paramref name="target" />, creating intermediate dotted-key tables.
    /// </summary>
    /// <param name="target">The row index of the table receiving the assignment.</param>
    /// <param name="path">The position on the segment stack of the dotted key path's first segment.</param>
    /// <param name="end">The position on the segment stack just past the path's last segment.</param>
    /// <param name="value">The row index of the value to assign.</param>
    /// <param name="keyStart">The position at which the key starts, used for errors about the key.</param>
    /// <param name="lexer">The lexer whose current token supplies the positions of other errors.</param>
    private void AssignKeyValue(int target, int path, int end, int value, KeyStart keyStart, ref Utf8TomlReader lexer)
    {
        int table = target;
        for (int i = path; i < end - 1; i++)
            table = WalkDottedSegment(table, _segments[i], keyStart, ref lexer);

        KeySegment key = _segments[end - 1];
        if (FindChild(table, key, lexer.Source) >= 0)
            throw keyStart.Error(TomlResourceStrings.Format_Invalid_TomlDuplicateKey);

        Link(table, value, key, keyed: true, keyStart.Offset, lexer.Source);
    }

    /// <summary>
    /// Walks (creating if necessary) a single intermediate table segment of a dotted key.
    /// </summary>
    /// <param name="table">The row index of the table to walk from.</param>
    /// <param name="key">The segment key.</param>
    /// <param name="keyStart">The position at which the dotted key starts, used for errors about the key.</param>
    /// <param name="lexer">The lexer whose current token supplies the positions of other errors.</param>
    /// <returns>The row index of the intermediate table.</returns>
    private int WalkDottedSegment(int table, KeySegment key, KeyStart keyStart, ref Utf8TomlReader lexer)
    {
        int existing = FindChild(table, key, lexer.Source);
        if (existing >= 0)
        {
            if (_rows[existing].Kind != TomlReaderNodeKind.Table)
                throw keyStart.Error(TomlResourceStrings.Format_Invalid_TomlKeyOnValue);
            if (HasFlag(existing, TomlReaderRowFlags.Inline))
                throw keyStart.Error(TomlResourceStrings.Format_Invalid_TomlExtendInlineTable);

            // Dotted keys may not extend a table already defined in [table] form (see toml-lang/toml#846).
            if (HasFlag(existing, TomlReaderRowFlags.HeaderDefined))
                throw keyStart.Error(TomlResourceStrings.Format_Invalid_TomlDuplicateTable);

            // Traversing an implicit super-table with a dotted key defines it via dotted keys: a later [table] header
            // may no longer re-open it, mirroring the rule that headers cannot redefine dotted-key tables.
            if (TryRemoveFlag(existing, TomlReaderRowFlags.ImplicitSuper))
                AddFlag(existing, TomlReaderRowFlags.Dotted);

            return existing;
        }

        int created = CreateChildTable(table, ref lexer);
        AddFlag(created, TomlReaderRowFlags.Dotted);
        Link(table, created, key, keyed: true, keyStart.Offset, lexer.Source);
        return created;
    }

    /// <summary>
    /// Appends a table row to the store and returns its index.
    /// </summary>
    /// <param name="offset">The source byte offset at which the table begins.</param>
    /// <param name="depth">
    /// The nesting depth of the table within its tree, which <see cref="CreateChildTable" /> bounds by
    /// <see cref="_maxDepth" />, so that it fits the row's single byte.
    /// </param>
    /// <returns>The row index of the new table.</returns>
    private int NewTable(int offset, int depth)
    {
        int index = ReserveRow();
        _rows[index] = new TomlReaderRow
        {
            Kind = TomlReaderNodeKind.Table,
            Offset = offset,
            Depth = (byte)depth,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
        };

        return index;
    }

    /// <summary>
    /// Appends an array row to the store and returns its index.
    /// </summary>
    /// <param name="offset">The source byte offset at which the array begins.</param>
    /// <returns>The row index of the new array.</returns>
    private int NewArray(int offset)
    {
        int index = ReserveRow();
        _rows[index] = new TomlReaderRow
        {
            Kind = TomlReaderNodeKind.Array,
            Offset = offset,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
        };

        return index;
    }

    /// <summary>
    /// Appends the row of the scalar whose token is current to the store, growing the rented buffer when it is full.
    /// </summary>
    /// <param name="lexer">The lexer positioned on a scalar token.</param>
    /// <returns>The index of the appended row.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a scalar, which reads as a local time.
    /// </exception>
    /// <remarks>
    /// The row is written whole, by <see cref="CreateScalarRow" />, so that nothing a previous user of the rented
    /// buffer left in it survives; the store counts it only once it is written.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AddScalarRow(ref Utf8TomlReader lexer)
    {
        if (_rowCount == _rows.Length)
            EnsureRowCapacity(_rowCount + 1);

        CreateScalarRow(ref lexer, out _rows[_rowCount]);
        if (_keyStrings is { } keyStrings)
            keyStrings[_rowCount] = null;

        return _rowCount++;
    }

    /// <summary>
    /// Takes the next row of the store for a row the caller writes whole, growing the rented buffer when it is full.
    /// </summary>
    /// <returns>The index of the row, which no key names yet.</returns>
    /// <remarks>
    /// The caller writes the whole row in place, so that nothing a previous user of the rented buffer left in it
    /// survives, and builds it there rather than passing it, which would copy it through the stack.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ReserveRow()
    {
        if (_rowCount == _rows.Length)
            EnsureRowCapacity(_rowCount + 1);

        if (_keyStrings is { } keyStrings)
            keyStrings[_rowCount] = null;

        return _rowCount++;
    }

    /// <summary>
    /// Ensures the rented row buffer, and the buffers parallel to it, can hold at least the supplied number of rows,
    /// moving them to larger rented buffers, of at least twice the size, when they cannot.
    /// </summary>
    /// <param name="capacity">The number of rows the buffer must be able to hold.</param>
    private void EnsureRowCapacity(int capacity)
    {
        if (capacity <= _rows.Length)
            return;

        TomlReaderRow[] previous = _rows;
        TomlReaderRow[] larger = ArrayPool<TomlReaderRow>.Shared.Rent(Math.Max(Math.Max(capacity, previous.Length * 2), MinimumRowCapacity));
        previous.AsSpan(0, _rowCount).CopyTo(larger);
        _rows = larger;
        if (previous.Length != 0)
            ArrayPool<TomlReaderRow>.Shared.Return(previous);

        if (_keyStrings is { } keyStrings)
        {
            string?[] largerKeys = ArrayPool<string?>.Shared.Rent(larger.Length);
            keyStrings.AsSpan(0, _rowCount).CopyTo(largerKeys);
            keyStrings.AsSpan(0, _rowCount).Clear();
            ArrayPool<string?>.Shared.Return(keyStrings);
            _keyStrings = largerKeys;
        }

        if (_keyOffsets is { } keyOffsets)
        {
            int[] largerOffsets = ArrayPool<int>.Shared.Rent(larger.Length);
            keyOffsets.AsSpan(0, _keyOffsetCount).CopyTo(largerOffsets);
            ArrayPool<int>.Shared.Return(keyOffsets);
            _keyOffsets = largerOffsets;
        }
    }

    /// <summary>
    /// Appends <paramref name="child" /> to the child list of <paramref name="parent" /> under the supplied key.
    /// </summary>
    /// <param name="parent">The row index of the parent container.</param>
    /// <param name="child">The row index of the child to append.</param>
    /// <param name="key">The key for the child within a table; ignored for an array element.</param>
    /// <param name="keyed">
    /// <see langword="true" /> when the child sits in a table under <paramref name="key" />; <see langword="false" />
    /// for an array element.
    /// </param>
    /// <param name="keyOffset">
    /// The byte offset at which the key naming the child starts, the first segment of a dotted key, or <c>-1</c> for an
    /// array element.
    /// </param>
    /// <param name="source">The source being parsed.</param>
    private void Link(int parent, int child, KeySegment key, bool keyed, int keyOffset, ReadOnlySpan<byte> source)
    {
        if (_keyOffsets is { } keyOffsets)
        {
            while (_keyOffsetCount <= child)
                keyOffsets[_keyOffsetCount++] = -1;

            keyOffsets[child] = keyOffset;
        }

        ref TomlReaderRow c = ref _rows[child];
        c.KeyStart = key.Start;
        c.KeyLength = key.Length;
        c.NextSibling = -1;
        if (keyed && _keyStrings is { } keyStrings)
            keyStrings[child] = _keys.GetString(KeyBytes(key, source));

        ref TomlReaderRow p = ref _rows[parent];
        if (p.FirstChild < 0)
            p.FirstChild = child;
        else
            _rows[p.LastChild].NextSibling = child;

        p.LastChild = child;
        p.ChildCount++;

        // Array elements are never looked up by key. Small tables walk their children; once a table grows past the
        // threshold it is indexed so subsequent key lookups are O(1).
        if (keyed && p.ChildCount >= IndexThreshold)
        {
            if ((p.Flags & TomlReaderRowFlags.Indexed) == 0)
            {
                p.Flags |= TomlReaderRowFlags.Indexed;
                IndexChildren(parent, source);
            }
            else
            {
                _index.Add(parent, child, TomlKeyIndex.Hash(parent, KeyBytes(key, source)));
            }
        }
    }

    /// <summary>
    /// Adds every child of <paramref name="table" /> to the hashed key index, called once when the table first crosses
    /// <see cref="IndexThreshold" />.
    /// </summary>
    /// <param name="table">The row index of the table to index.</param>
    /// <param name="source">The source being parsed.</param>
    private void IndexChildren(int table, ReadOnlySpan<byte> source)
    {
        int child = _rows[table].FirstChild;
        while (child >= 0)
        {
            _index.Add(table, child, TomlKeyIndex.Hash(table, _rows[child].GetKey(source, _escapedKeys)));
            child = _rows[child].NextSibling;
        }
    }

    /// <summary>
    /// Finds the child of <paramref name="table" /> with the supplied key.
    /// </summary>
    /// <param name="table">The row index of the table to search.</param>
    /// <param name="key">The key to find.</param>
    /// <param name="source">The source being parsed.</param>
    /// <returns>The row index of the matching child, or <c>-1</c> when none matches.</returns>
    private int FindChild(int table, KeySegment key, ReadOnlySpan<byte> source)
    {
        ReadOnlySpan<byte> bytes = KeyBytes(key, source);
        ReadOnlySpan<byte> escapedKeys = _escapedKeys;

        // An indexed (large) table resolves the key from the hash index; a small table walks its children.
        ref TomlReaderRow row = ref _rows[table];
        if ((row.Flags & TomlReaderRowFlags.Indexed) != 0)
            return _index.Find(table, bytes, TomlKeyIndex.Hash(table, bytes), _rows, source, escapedKeys);

        int child = row.FirstChild;
        while (child >= 0)
        {
            ref TomlReaderRow candidate = ref _rows[child];
            if (candidate.KeyByteCount == bytes.Length && candidate.GetKey(source, escapedKeys).SequenceEqual(bytes))
                return child;

            child = candidate.NextSibling;
        }

        return -1;
    }

    /// <summary>
    /// Indicates whether the row at the supplied index carries the supplied structural flag.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <param name="flag">The flag to test.</param>
    /// <returns><see langword="true" /> when the flag is set; otherwise <see langword="false" />.</returns>
    private bool HasFlag(int index, TomlReaderRowFlags flag) =>
        (_rows[index].Flags & flag) != 0;

    /// <summary>
    /// Sets the supplied structural flag on the row at the supplied index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <param name="flag">The flag to set.</param>
    private void AddFlag(int index, TomlReaderRowFlags flag) =>
        _rows[index].Flags |= flag;

    /// <summary>
    /// Clears the supplied structural flag on the row at the supplied index.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <param name="flag">The flag to clear.</param>
    private void RemoveFlag(int index, TomlReaderRowFlags flag) =>
        _rows[index].Flags &= ~flag;

    /// <summary>
    /// Clears the supplied flag and reports whether it had been set.
    /// </summary>
    /// <param name="index">The row index.</param>
    /// <param name="flag">The flag to clear.</param>
    /// <returns><see langword="true" /> when the flag had been set; otherwise <see langword="false" />.</returns>
    private bool TryRemoveFlag(int index, TomlReaderRowFlags flag)
    {
        if (!HasFlag(index, flag))
            return false;

        RemoveFlag(index, flag);
        return true;
    }
}
