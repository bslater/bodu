// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilder.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;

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
/// </remarks>
internal sealed partial class TomlDocumentBuilder
{
    /// <summary>The child count at which a table switches from a linear sibling scan to a hashed key index.</summary>
    /// <remarks>
    /// Small tables scan their sibling chain directly, so a typical document allocates neither collection below. Only a
    /// table that grows past this threshold builds an index, converting an otherwise O(n²) large-flat-table parse (a
    /// linear key scan per inserted key) into O(n) while leaving small-document allocation unchanged.
    /// </remarks>
    private const int ChildIndexThreshold = 1024;

    /// <summary>The smallest row buffer the builder rents, enough for the root table and a few keys.</summary>
    private const int MinimumRowCapacity = 16;

    /// <summary>The flat row store, with the document root table at index 0, in a buffer rented from the shared pool; only the first <see cref="_rowCount" /> rows are in use.</summary>
    private TomlReaderRow[] _rows = [];

    /// <summary>The number of rows appended to <see cref="_rows" />.</summary>
    private int _rowCount;

    /// <summary>Maps each keyed child of an indexed table to its row index by (parent row, key); lazily allocated.</summary>
    private Dictionary<(int Parent, string Key), int>? _childIndex;

    /// <summary>The parent rows whose children are tracked in <see cref="_childIndex" />; lazily allocated.</summary>
    private HashSet<int>? _indexedParents;

    /// <summary>
    /// Gets the hashed key index built for tables that crossed <see cref="ChildIndexThreshold" />, or
    /// <see langword="null" /> when no table did. Read after <see cref="Parse" /> so the document can inherit the index
    /// instead of falling back to linear property scans over large tables.
    /// </summary>
    /// <value>The child index, or <see langword="null" />.</value>
    internal Dictionary<(int Parent, string Key), int>? ChildIndex => _childIndex;

    /// <summary>
    /// Gets the parent rows tracked in <see cref="ChildIndex" />, or <see langword="null" /> when no table crossed the
    /// threshold.
    /// </summary>
    /// <value>The indexed parents, or <see langword="null" />.</value>
    internal HashSet<int>? IndexedParents => _indexedParents;

    /// <summary>
    /// Gets where the key that names each row starts, recorded when <see cref="Parse" /> was asked to record it.
    /// </summary>
    /// <value>
    /// The byte offset of each row's key, the first segment of a dotted key, indexed by row and <c>-1</c> for a row no
    /// key names; or <see langword="null" /> when the offsets were not recorded.
    /// </value>
    internal List<int>? KeyOffsets => _keyOffsets;

    /// <summary>Per-depth scratch lists reused to collect the segments of a key path without allocating a list per key. Indexed by the current nesting <see cref="_depth" />, so an outer key path is never overwritten by an inner path read while the outer value is being materialized.</summary>
    private readonly List<List<string>> _pathScratch = [];

    /// <summary>The keys this parse has decoded, through which every key segment is read, so that a key the document repeats, in every table of an array of tables for one, is held by one string; emptied when <see cref="Parse" /> ends.</summary>
    private readonly KeyStringCache _keys = new();

    /// <summary>The TOML specification version whose grammar features the lexer enforces.</summary>
    private readonly TomlSpecVersion _specVersion;

    /// <summary>The maximum nesting depth of tables and arrays the builder will accept, clamped to <see cref="TomlLimits.AbsoluteMaxDepth" />.</summary>
    private readonly int _maxDepth;

    /// <summary>The current nesting depth of arrays and inline tables, used to enforce <see cref="_maxDepth" />.</summary>
    private int _depth;

    /// <summary>The row index of the table that bare key/value pairs are currently assigned to.</summary>
    private int _current;

    /// <summary>Where the key that names each row starts, indexed by row, while <see cref="Parse" /> records them; otherwise <see langword="null" />.</summary>
    private List<int>? _keyOffsets;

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
        _specVersion = specVersion;
        _maxDepth = Math.Min(maxDepth, TomlLimits.AbsoluteMaxDepth);
        _current = NewTable(0, 0);
    }

    /// <summary>
    /// Parses the supplied UTF-8 TOML source and returns the flat row store, with the root table at index 0.
    /// </summary>
    /// <param name="source">The UTF-8 TOML source bytes.</param>
    /// <param name="recordKeyOffsets">
    /// <see langword="true" /> to record where the key that names each row starts, read back from
    /// <see cref="KeyOffsets" />.
    /// </param>
    /// <returns>The flat row store describing the document, exactly as long as the number of rows.</returns>
    /// <exception cref="TomlFormatException">Thrown when the source is not valid TOML.</exception>
    /// <remarks>
    /// The rows accumulate in a buffer rented from the shared pool, pre-sized from the source length, and are copied
    /// once into the exact-length array returned; the rented buffer goes back to the pool, cleared of its keys, whether
    /// or not the parse succeeds, so a parse allocates no row storage beyond what the document keeps. The rows do not
    /// hold where their keys start, which only a consumer that reports an error about a key needs, so the offsets are
    /// recorded apart from them and only on request. The keys are decoded through a cache that the parse empties when
    /// it ends, so each distinct key is decoded once and the rows a repeated key names share its string.
    /// </remarks>
    internal TomlReaderRow[] Parse(ReadOnlySpan<byte> source, bool recordKeyOffsets = false)
    {
        EnsureRowCapacity(EstimateRowCapacity(source.Length));
        _keyOffsets = recordKeyOffsets ? [] : null;

        try
        {
            var lexer = new Utf8TomlReader(source, new TomlReaderOptions { SpecVersion = _specVersion, MaxDepth = _maxDepth });
            while (lexer.Read())
            {
                switch (lexer.TokenType)
                {
                    case TomlTokenType.Comment:
                        break;

                    case TomlTokenType.TableHeader:
                        DefineStandardTable(ReadHeaderPath(ref lexer, out int tableKeyOffset), tableKeyOffset, ref lexer);
                        break;

                    case TomlTokenType.ArrayTableHeader:
                        DefineArrayTable(ReadHeaderPath(ref lexer, out int arrayKeyOffset), arrayKeyOffset, ref lexer);
                        break;

                    case TomlTokenType.Key:
                    default:
                        ReadKeyValue(_current, ref lexer);
                        break;
                }
            }

            return _rows.AsSpan(0, _rowCount).ToArray();
        }
        finally
        {
            ReleaseRows();
            _keys.Release();
        }
    }

    /// <summary>
    /// Estimates the number of rows a document of the supplied byte length will produce, used to size the row store so
    /// it grows without repeated doubling for typical documents.
    /// </summary>
    /// <param name="sourceLength">The UTF-8 source length in bytes.</param>
    /// <returns>The initial row-store capacity.</returns>
    /// <remarks>
    /// Flat TOML produces roughly one row per dozen bytes of key/value text. The estimate is clamped to a ceiling so a
    /// large but sparse document - for example one dominated by long string values - cannot over-reserve the store;
    /// such a document simply grows it on demand instead.
    /// </remarks>
    private static int EstimateRowCapacity(int sourceLength) =>
        Math.Clamp(sourceLength / 12, 4, 4096);

    /// <summary>
    /// Reads the key segments of a header whose <see cref="TomlTokenType.TableHeader" /> or
    /// <see cref="TomlTokenType.ArrayTableHeader" /> token is current.
    /// </summary>
    /// <param name="lexer">The lexer to read from.</param>
    /// <param name="keyOffset">When this method returns, the byte offset at which the header's key starts.</param>
    /// <returns>The key segments in order, held in the depth's reusable scratch list.</returns>
    private List<string> ReadHeaderPath(ref Utf8TomlReader lexer, out int keyOffset)
    {
        _ = lexer.Read();
        keyOffset = lexer.TokenStartIndex;
        return ReadKeyPath(ref lexer);
    }

    /// <summary>
    /// Reads the remaining segments of a dotted key path whose first <see cref="TomlTokenType.Key" /> token is current.
    /// </summary>
    /// <param name="lexer">The lexer to read from.</param>
    /// <returns>The key segments in order, held in the depth's reusable scratch list.</returns>
    /// <remarks>
    /// The returned list is scratch reused for the next path read at the same depth, so the caller must consume it
    /// before reading another path at that depth. The key strings it holds are independent and remain valid once
    /// extracted. A segment without escapes is read through the parse's key cache, so a key read before is the string
    /// decoded the first time.
    /// </remarks>
    private List<string> ReadKeyPath(ref Utf8TomlReader lexer)
    {
        List<string> keys = RentPath();
        keys.Add(lexer.GetKeyString(_keys));
        while (!lexer.IsFinalKeySegment)
        {
            _ = lexer.Read();
            keys.Add(lexer.GetKeyString(_keys));
        }

        return keys;
    }

    /// <summary>
    /// Returns a cleared scratch list for collecting the segments of a key path at the current nesting depth.
    /// </summary>
    /// <returns>A reusable, empty list scoped to <see cref="_depth" />.</returns>
    private List<string> RentPath()
    {
        while (_pathScratch.Count <= _depth)
            _pathScratch.Add([]);

        List<string> path = _pathScratch[_depth];
        path.Clear();
        return path;
    }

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
    private int ReadValueAtCurrent(ref Utf8TomlReader lexer)
    {
        switch (lexer.TokenType)
        {
            case TomlTokenType.StartArray:
            {
                EnterDepth(ref lexer);
                int array = NewArray(lexer.TokenStartIndex);
                while (true)
                {
                    _ = lexer.Read();
                    if (lexer.TokenType == TomlTokenType.Comment)
                        continue;
                    if (lexer.TokenType == TomlTokenType.EndArray)
                        break;

                    Link(array, ReadValueAtCurrent(ref lexer), null, -1);
                }

                LeaveDepth();
                return array;
            }

            case TomlTokenType.StartInlineTable:
            {
                EnterDepth(ref lexer);
                int table = NewTable(lexer.TokenStartIndex, 0);
                while (true)
                {
                    _ = lexer.Read();
                    if (lexer.TokenType == TomlTokenType.Comment)
                        continue;
                    if (lexer.TokenType == TomlTokenType.EndInlineTable)
                        break;

                    ReadKeyValue(table, ref lexer);
                }

                AddFlag(table, TomlReaderRowFlags.Inline);
                LeaveDepth();
                return table;
            }

            case TomlTokenType.String:
                return NewScalar(TomlTokenType.String, lexer.TokenStartIndex, bits: TomlReaderRow.PackStringSpan(lexer.ValueStart, lexer.ValueLength, lexer.HasEscapes));

            case TomlTokenType.Integer:
                return NewScalar(TomlTokenType.Integer, lexer.TokenStartIndex, bits: lexer.GetInt64());

            case TomlTokenType.Float:
                return NewScalar(TomlTokenType.Float, lexer.TokenStartIndex, bits: BitConverter.DoubleToInt64Bits(lexer.GetDouble()));

            case TomlTokenType.Boolean:
                return NewScalar(TomlTokenType.Boolean, lexer.TokenStartIndex, bits: lexer.GetBoolean() ? 1L : 0L);

            case TomlTokenType.OffsetDateTime:
            {
                DateTimeOffset dateTimeOffset = lexer.GetDateTimeOffset();
                return NewScalar(TomlTokenType.OffsetDateTime, lexer.TokenStartIndex, bits: dateTimeOffset.Ticks, offsetMinutes: (short)(dateTimeOffset.Offset.Ticks / TimeSpan.TicksPerMinute));
            }

            case TomlTokenType.LocalDateTime:
                return NewScalar(TomlTokenType.LocalDateTime, lexer.TokenStartIndex, bits: lexer.GetDateTime().Ticks);

            case TomlTokenType.LocalDate:
                return NewScalar(TomlTokenType.LocalDate, lexer.TokenStartIndex, bits: lexer.GetDateOnly().DayNumber);

            case TomlTokenType.LocalTime:
            default:
                return NewScalar(TomlTokenType.LocalTime, lexer.TokenStartIndex, bits: lexer.GetTimeOnly().Ticks);
        }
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
    /// Defines a standard table at <paramref name="path" /> and makes it the current table.
    /// </summary>
    /// <param name="path">The table key path.</param>
    /// <param name="keyOffset">The byte offset at which the header's key starts.</param>
    /// <param name="lexer">The lexer whose current token supplies error positions.</param>
    private void DefineStandardTable(List<string> path, int keyOffset, ref Utf8TomlReader lexer)
    {
        int table = 0;
        for (int i = 0; i < path.Count - 1; i++)
            table = WalkHeaderSegment(table, path[i], keyOffset, ref lexer);

        string key = path[^1];
        int existing = FindChild(table, key);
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
        Link(table, created, key, keyOffset);
        AddFlag(created, TomlReaderRowFlags.HeaderDefined);
        _current = created;
    }

    /// <summary>
    /// Defines (or appends to) an array of tables at <paramref name="path" /> and makes the new element the current
    /// table.
    /// </summary>
    /// <param name="path">The array key path.</param>
    /// <param name="keyOffset">The byte offset at which the header's key starts.</param>
    /// <param name="lexer">The lexer whose current token supplies error positions.</param>
    private void DefineArrayTable(List<string> path, int keyOffset, ref Utf8TomlReader lexer)
    {
        int table = 0;
        for (int i = 0; i < path.Count - 1; i++)
            table = WalkHeaderSegment(table, path[i], keyOffset, ref lexer);

        string key = path[^1];
        int array;
        int existing = FindChild(table, key);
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
            Link(table, array, key, keyOffset);
        }

        int element = CreateChildTable(table, ref lexer);
        Link(array, element, null, -1);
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
    private int WalkHeaderSegment(int table, string key, int keyOffset, ref Utf8TomlReader lexer)
    {
        if (HasFlag(table, TomlReaderRowFlags.Inline))
            throw lexer.TokenError(TomlResourceStrings.Format_Invalid_TomlExtendInlineTable);

        int existing = FindChild(table, key);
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
        Link(table, created, key, keyOffset);
        AddFlag(created, TomlReaderRowFlags.ImplicitSuper);
        return created;
    }

    /// <summary>
    /// Creates a child table one level beneath <paramref name="parent" />, enforcing the maximum nesting depth.
    /// </summary>
    /// <param name="parent">The row index of the table the child will be added under.</param>
    /// <param name="lexer">The lexer whose current token supplies error positions.</param>
    /// <returns>The row index of the created table.</returns>
    /// <exception cref="TomlFormatException">
    /// Thrown when the child would exceed the configured maximum depth.
    /// </exception>
    private int CreateChildTable(int parent, ref Utf8TomlReader lexer)
    {
        if (_rows[parent].Depth >= _maxDepth)
            throw lexer.TokenError(string.Format(CultureInfo.CurrentCulture, TomlResourceStrings.Format_Invalid_TomlNestingTooDeep, _maxDepth));

        return NewTable(lexer.TokenStartIndex, _rows[parent].Depth + 1);
    }

    /// <summary>
    /// Reads a key/value pair and assigns it under <paramref name="target" />.
    /// </summary>
    /// <param name="target">The row index of the table receiving the assignment.</param>
    /// <param name="lexer">The lexer, positioned on the pair's first key token.</param>
    /// <remarks>
    /// The key can be assigned only once its value has been read, so its start is recorded first: an error about the
    /// key is then reported where the key starts, not at the value the lexer has moved on to.
    /// </remarks>
    private void ReadKeyValue(int target, ref Utf8TomlReader lexer)
    {
        var keyStart = new KeyStart(lexer.LineNumber, lexer.ColumnNumber, lexer.TokenStartIndex);
        List<string> path = ReadKeyPath(ref lexer);
        int value = ReadValue(ref lexer);
        AssignKeyValue(target, path, value, keyStart, ref lexer);
    }

    /// <summary>
    /// Assigns a key/value pair under <paramref name="target" />, creating intermediate dotted-key tables.
    /// </summary>
    /// <param name="target">The row index of the table receiving the assignment.</param>
    /// <param name="path">The dotted key path.</param>
    /// <param name="value">The row index of the value to assign.</param>
    /// <param name="keyStart">The position at which the key starts, used for errors about the key.</param>
    /// <param name="lexer">The lexer whose current token supplies the positions of other errors.</param>
    private void AssignKeyValue(int target, List<string> path, int value, KeyStart keyStart, ref Utf8TomlReader lexer)
    {
        int table = target;
        for (int i = 0; i < path.Count - 1; i++)
            table = WalkDottedSegment(table, path[i], keyStart, ref lexer);

        string key = path[^1];
        if (FindChild(table, key) >= 0)
            throw keyStart.Error(TomlResourceStrings.Format_Invalid_TomlDuplicateKey);

        Link(table, value, key, keyStart.Offset);
    }

    /// <summary>
    /// Walks (creating if necessary) a single intermediate table segment of a dotted key.
    /// </summary>
    /// <param name="table">The row index of the table to walk from.</param>
    /// <param name="key">The segment key.</param>
    /// <param name="keyStart">The position at which the dotted key starts, used for errors about the key.</param>
    /// <param name="lexer">The lexer whose current token supplies the positions of other errors.</param>
    /// <returns>The row index of the intermediate table.</returns>
    private int WalkDottedSegment(int table, string key, KeyStart keyStart, ref Utf8TomlReader lexer)
    {
        int existing = FindChild(table, key);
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
        Link(table, created, key, keyStart.Offset);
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
        return AddRow(new TomlReaderRow
        {
            Kind = TomlReaderNodeKind.Table,
            Offset = offset,
            Depth = (byte)depth,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
        });
    }

    /// <summary>
    /// Appends an array row to the store and returns its index.
    /// </summary>
    /// <param name="offset">The source byte offset at which the array begins.</param>
    /// <returns>The row index of the new array.</returns>
    private int NewArray(int offset)
    {
        return AddRow(new TomlReaderRow
        {
            Kind = TomlReaderNodeKind.Array,
            Offset = offset,
            FirstChild = -1,
            LastChild = -1,
            NextSibling = -1,
        });
    }

    /// <summary>
    /// Appends a scalar row to the store and returns its index.
    /// </summary>
    /// <param name="tokenType">The token type that classifies the scalar.</param>
    /// <param name="offset">The source byte offset at which the scalar begins.</param>
    /// <param name="bits">The packed payload: a value-type scalar's value, or a string scalar's content span.</param>
    /// <param name="offsetMinutes">The UTC offset in whole minutes for an offset date-time; otherwise zero.</param>
    /// <returns>The row index of the new scalar.</returns>
    private int NewScalar(TomlTokenType tokenType, int offset, long bits = 0L, short offsetMinutes = 0)
    {
        // A scalar's payload shares its bytes with a container's child links, so only the scalar's own fields are set.
        return AddRow(new TomlReaderRow
        {
            Kind = TomlReaderNodeKind.Scalar,
            TokenType = tokenType,
            ScalarBits = bits,
            ScalarOffsetMinutes = offsetMinutes,
            Offset = offset,
            NextSibling = -1,
        });
    }

    /// <summary>
    /// Appends a row to the store, growing the rented buffer when it is full.
    /// </summary>
    /// <param name="row">The row to append.</param>
    /// <returns>The index of the appended row.</returns>
    private int AddRow(TomlReaderRow row)
    {
        if (_rowCount == _rows.Length)
            EnsureRowCapacity(_rowCount + 1);

        _rows[_rowCount] = row;
        return _rowCount++;
    }

    /// <summary>
    /// Ensures the rented row buffer can hold at least the supplied number of rows, moving the rows to a larger rented
    /// buffer, of at least twice the size, when it cannot.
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
        ReturnRows(previous, _rowCount);
    }

    /// <summary>
    /// Returns the rented row buffer to the pool and empties the store.
    /// </summary>
    private void ReleaseRows()
    {
        ReturnRows(_rows, _rowCount);
        _rows = [];
        _rowCount = 0;
    }

    /// <summary>
    /// Returns a rented row buffer to the pool, first clearing the rows in use so that the pool holds no reference to
    /// their keys.
    /// </summary>
    /// <param name="rows">The rented buffer, or an empty array when none was rented.</param>
    /// <param name="count">The number of rows in use at the start of <paramref name="rows" />.</param>
    private static void ReturnRows(TomlReaderRow[] rows, int count)
    {
        if (rows.Length == 0)
            return;

        rows.AsSpan(0, count).Clear();
        ArrayPool<TomlReaderRow>.Shared.Return(rows);
    }

    /// <summary>
    /// Appends <paramref name="child" /> to the child list of <paramref name="parent" /> under the supplied key.
    /// </summary>
    /// <param name="parent">The row index of the parent container.</param>
    /// <param name="child">The row index of the child to append.</param>
    /// <param name="key">The key for the child within a table, or <see langword="null" /> for an array element.</param>
    /// <param name="keyOffset">
    /// The byte offset at which the key naming the child starts, the first segment of a dotted key, or <c>-1</c> for an
    /// array element.
    /// </param>
    private void Link(int parent, int child, string? key, int keyOffset)
    {
        if (_keyOffsets is not null)
        {
            while (_keyOffsets.Count <= child)
                _keyOffsets.Add(-1);

            _keyOffsets[child] = keyOffset;
        }

        ref TomlReaderRow c = ref _rows[child];
        c.Key = key;
        c.NextSibling = -1;

        ref TomlReaderRow p = ref _rows[parent];
        if (p.FirstChild < 0)
            p.FirstChild = child;
        else
            _rows[p.LastChild].NextSibling = child;

        p.LastChild = child;
        p.ChildCount++;

        // Array elements (null key) are never looked up by key. Small tables stay on the linear scan; once a table
        // grows past the threshold it is indexed so subsequent key lookups are O(1).
        if (key is not null && p.ChildCount >= ChildIndexThreshold)
        {
            _indexedParents ??= [];
            _childIndex ??= [];

            if (_indexedParents.Add(parent))
                BuildChildIndex(parent);
            else
                _childIndex[(parent, key)] = child;
        }
    }

    /// <summary>
    /// Populates <see cref="_childIndex" /> with every keyed child of <paramref name="parent" />, called once when a
    /// table first crosses <see cref="ChildIndexThreshold" />.
    /// </summary>
    /// <param name="parent">The row index of the table to index.</param>
    private void BuildChildIndex(int parent)
    {
        int child = _rows[parent].FirstChild;
        while (child >= 0)
        {
            string? childKey = _rows[child].Key;
            if (childKey is not null)
                _childIndex![(parent, childKey)] = child;

            child = _rows[child].NextSibling;
        }
    }

    /// <summary>
    /// Finds the child of <paramref name="table" /> with the supplied key.
    /// </summary>
    /// <param name="table">The row index of the table to search.</param>
    /// <param name="key">The key to find.</param>
    /// <returns>The row index of the matching child, or <c>-1</c> when none matches.</returns>
    private int FindChild(int table, string key)
    {
        // An indexed (large) table resolves the key from the hash index; a small table scans its sibling chain.
        if (_indexedParents is not null && _indexedParents.Contains(table))
            return _childIndex!.TryGetValue((table, key), out int indexed) ? indexed : -1;

        int child = _rows[table].FirstChild;
        while (child >= 0)
        {
            if (string.Equals(_rows[child].Key, key, StringComparison.Ordinal))
                return child;

            child = _rows[child].NextSibling;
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
