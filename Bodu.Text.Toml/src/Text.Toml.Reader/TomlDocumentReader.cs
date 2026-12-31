// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// Provides a forward-only cursor over the normalized, tree-order token stream of a parsed TOML document, serving as
/// the binding layer through which converters consume values. The reader is a <see langword="ref struct" />, so it
/// cannot be boxed or captured; pass it by <see langword="ref" /> to thread it through a converter.
/// </summary>
/// <remarks>
/// <para>
/// TOML cannot be tokenized into tree order in a single forward pass: out-of-line <c>[table]</c> and
/// <c>[[array-of-tables]]</c> headers contribute to structure declared elsewhere in the document. The constructor
/// therefore parses the entire document up front - scanning the UTF-8 bytes with <see cref="Utf8TomlReader" /> and
/// enforcing TOML's key, value, table, and array-of-tables rules through <see cref="TomlDocumentBuilder" /> - into a
/// flat row store, and <see cref="Read" /> advances a depth-first cursor over that store, emitting the normalized token
/// stream on demand rather than materializing it. This type walks a parsed document; <see cref="Utf8TomlReader" />
/// reads the UTF-8 source in document order.
/// </para>
/// <para>
/// The stream is normalized: the several TOML spellings of structure collapse to a single nested shape. A header table,
/// a dotted key, and an inline <c>{ … }</c> table all surface as <see cref="TomlTokenType.PropertyName" /> followed by
/// <see cref="TomlTokenType.StartTable" /> … <see cref="TomlTokenType.EndTable" />, with out-of-line headers merged
/// into the correct nested table. An array-of-tables surfaces as <see cref="TomlTokenType.StartArray" /> whose elements
/// are each a <see cref="TomlTokenType.StartTable" />. Scalars are decoded once during parsing and exposed through the
/// typed accessors.
/// </para>
/// <para>
/// Because parsing happens in the constructor, a malformed document raises <see cref="TomlFormatException" /> from the
/// constructor rather than from <see cref="Read" />.
/// </para>
/// <para>
/// Date-time values map onto the CLR date and time types, which imposes three deliberate deviations from the RFC 3339
/// grammar that TOML incorporates by reference: a leap second (<c>23:59:60</c>) is rejected because
/// <see cref="DateTime" /> and <see cref="TimeOnly" /> cannot represent second 60; year <c>0000</c> is rejected because
/// the CLR calendar begins at year 1; and offsets beyond ±14:00 are rejected by <see cref="DateTimeOffset" />. Each
/// surfaces as a <see cref="TomlFormatException" />.
/// </para>
/// </remarks>
public ref partial struct TomlDocumentReader
{
    /// <summary>The initial capacity of the traversal stack; it grows on demand for documents nested deeper than this.</summary>
    internal const int InitialStackDepth = 8;

    /// <summary>The bytes that a finite float literal can hold.</summary>
    private static readonly SearchValues<byte> s_floatBytes = SearchValues.Create("+-.0123456789Ee_"u8);

    /// <summary>The UTF-8 source bytes, retained so a string value and a key can be decoded on demand and a token's byte offset mapped to a line and column on a binding failure. Held as a span because the reader is a <see langword="ref struct" /> scoped to a single read.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The decoded key of each row, indexed by row and <see langword="null" /> for a row no key names, when the parse decoded the keys; otherwise <see langword="null" />, and a key is decoded when it is read, through the key cache of <see cref="_workspace" />.</summary>
    private readonly string?[]? _keyStrings;

    /// <summary>The store of the decoded bytes of the keys spelled with escapes, which the rows of such keys refer to, or <see langword="null" /> when no key was spelled with escapes.</summary>
    private readonly byte[]? _escapedKeys;

    /// <summary>Where the key that names each row starts, indexed by row with <c>-1</c> for a row no key names, when the reader was asked to record it; otherwise <see langword="null" />.</summary>
    private readonly int[]? _keyOffsets;

    /// <summary>The number of entries of <see cref="_keyOffsets" /> in use; a row at or past it was not named by a key.</summary>
    private readonly int _keyOffsetCount;

    /// <summary>The flat row store the cursor walks, with the document root at index 0; empty once a pooled reader is released.</summary>
    private TomlReaderRow[] _rows;

    /// <summary>For a pooled reader, the builder whose rented buffers the reader walks in place until <see cref="Release" /> returns them; <see langword="null" /> for a reader that owns copies of them, and once released.</summary>
    private TomlDocumentBuilder? _workspace;

    /// <summary>A lazily created garbage-collected copy of <see cref="_source" />, materialized on the first <see cref="GetOwnedSource" /> so that subtree documents from <c>TomlDocument.ParseValue</c> can retain the source the reader holds only as a span. Every such document from one read shares this single copy.</summary>
    private byte[]? _ownedSource;

    /// <summary>The stack of open containers, one frame per open table or array, innermost last.</summary>
    private Frame[] _stack;

    /// <summary>The number of open containers on <see cref="_stack" />, counting the document-root table. The publicly reported <see cref="CurrentDepth" /> excludes the root, so it is this value less one.</summary>
    private int _depth;

    /// <summary>Whether the first <see cref="Read" /> has occurred, after which the cursor is positioned within the store.</summary>
    private bool _started;

    /// <summary>The kind of the current token.</summary>
    private TomlTokenType _tokenType;

    /// <summary>The zero-based source byte offset at which the current token begins.</summary>
    private int _offset;

    /// <summary>The row index of the value the current token belongs to: the value row for a property name, scalar, or container start; the container row for a container end.</summary>
    private int _currentRow;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocumentReader" /> struct over the supplied bytes, enforcing
    /// strict TOML v1.0.0.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <exception cref="TomlFormatException">Thrown when the bytes are not a valid TOML document.</exception>
    public TomlDocumentReader(ReadOnlySpan<byte> utf8Toml)
        : this(utf8Toml, default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocumentReader" /> struct over the supplied bytes using the
    /// supplied options.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <param name="options">
    /// The reader options controlling the specification version and maximum nesting depth.
    /// </param>
    /// <exception cref="TomlFormatException">Thrown when the bytes are not a valid TOML document.</exception>
    /// <remarks>
    /// A <see cref="TomlReaderOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64 so that an unbounded configured value cannot drive the parser
    /// into a <see cref="StackOverflowException" />; a document nested deeper than the effective limit throws
    /// <see cref="TomlFormatException" />.
    /// </remarks>
    public TomlDocumentReader(ReadOnlySpan<byte> utf8Toml, TomlReaderOptions options)
        : this(utf8Toml, options, recordKeyOffsets: false, pooled: false)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocumentReader" /> struct over the supplied bytes using the
    /// supplied options, recording where each key starts when asked, and walking the parse's pooled buffers in place
    /// when asked.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <param name="options">
    /// The reader options controlling the specification version and maximum nesting depth.
    /// </param>
    /// <param name="recordKeyOffsets">
    /// <see langword="true" /> to record where the key that names each value starts, for
    /// <see cref="CreateFormatException" />.
    /// </param>
    /// <param name="pooled">
    /// <see langword="true" /> to walk the parse's buffers, rented from the shared pools, in place, and decode each key
    /// when it is read; the caller must then call <see cref="Release" /> once it is done with the reader.
    /// <see langword="false" /> to copy the rows, with every key decoded, into buffers the reader owns, and return the
    /// rented ones at once.
    /// </param>
    /// <exception cref="TomlFormatException">Thrown when the bytes are not a valid TOML document.</exception>
    /// <param name="recordComments">
    /// <see langword="true" /> to record the comments for <see cref="Comments" />, which a pooled reader has.
    /// </param>
    /// <remarks>
    /// A reader that records key offsets positions an error about a key at the key rather than at its value, at the
    /// cost of one offset per row; only a consumer that reports such errors asks for them. A pooled reader allocates
    /// nothing for the parse in steady state, and must not be used once released; its buffers go back to the pools when
    /// the constructor throws, too.
    /// </remarks>
    internal TomlDocumentReader(ReadOnlySpan<byte> utf8Toml, TomlReaderOptions options, bool recordKeyOffsets, bool pooled, bool recordComments = false)
    {
        int maxDepth = options.MaxDepth <= 0 ? TomlLimits.AbsoluteMaxDepth : Math.Min(options.MaxDepth, TomlLimits.AbsoluteMaxDepth);

        TomlDocumentBuilder builder = TomlDocumentBuilder.Rent(options.SpecVersion, maxDepth);
        try
        {
            builder.Build(utf8Toml, decodeKeys: !pooled, recordKeyOffsets, recordComments);
            if (pooled)
            {
                _rows = builder.Rows;
                _keyStrings = null;
                _escapedKeys = builder.EscapedKeys;
                _keyOffsets = builder.KeyOffsets;
                _keyOffsetCount = builder.KeyOffsetCount;
                _stack = builder.TakeFrames();
                _workspace = builder;
            }
            else
            {
                int rowCount = builder.RowCount;
                _rows = builder.Rows.AsSpan(0, rowCount).ToArray();
                _keyStrings = builder.KeyStrings!.AsSpan(0, rowCount).ToArray();
                _escapedKeys = builder.EscapedKeys?.AsSpan(0, builder.EscapedKeyCount).ToArray();
                _keyOffsets = builder.KeyOffsets?.AsSpan(0, builder.KeyOffsetCount).ToArray();
                _keyOffsetCount = builder.KeyOffsetCount;
                _stack = new Frame[InitialStackDepth];
                _workspace = null;
                builder.Return();
            }
        }
        catch
        {
            builder.Return();
            throw;
        }

        _source = utf8Toml;
        _depth = 0;
        _started = false;
        _tokenType = TomlTokenType.None;
        _offset = 0;
        _currentRow = -1;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocumentReader" /> struct over the supplied sequence, enforcing
    /// strict TOML v1.0.0.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <exception cref="TomlFormatException">Thrown when the bytes are not a valid TOML document.</exception>
    /// <remarks>
    /// A single-segment sequence is parsed in place; a multi-segment sequence is copied once into a contiguous buffer
    /// before parsing.
    /// </remarks>
    public TomlDocumentReader(in System.Buffers.ReadOnlySequence<byte> utf8Toml)
        : this(utf8Toml, default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocumentReader" /> struct over the supplied sequence using the
    /// supplied options.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <param name="options">
    /// The reader options controlling the specification version and maximum nesting depth.
    /// </param>
    /// <exception cref="TomlFormatException">Thrown when the bytes are not a valid TOML document.</exception>
    /// <remarks>
    /// A single-segment sequence is parsed in place; a multi-segment sequence is copied once into a contiguous buffer
    /// before parsing.
    /// </remarks>
    public TomlDocumentReader(in System.Buffers.ReadOnlySequence<byte> utf8Toml, TomlReaderOptions options)
        : this(utf8Toml.IsSingleSegment ? utf8Toml.FirstSpan : System.Buffers.BuffersExtensions.ToArray(utf8Toml), options)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlDocumentReader" /> struct over a store of one scalar row, which
    /// the caller rewrites for each value and positions the reader on with <see cref="PositionOnScalar" />.
    /// </summary>
    /// <param name="scalar">
    /// The store, whose one row the caller writes as <see cref="TomlDocumentBuilder.CreateScalarRow" /> creates it.
    /// </param>
    /// <param name="source">The UTF-8 source bytes the row refers to.</param>
    /// <remarks>
    /// A scalar converter reads a value through the current token's row and the source alone, so it reads a value
    /// through this reader exactly as it reads the same value from a parsed document's store. The reader has no
    /// container to walk: it is never asked for another token, and <see cref="Read" /> on it returns
    /// <see langword="false" />.
    /// </remarks>
    internal TomlDocumentReader(TomlReaderRow[] scalar, ReadOnlySpan<byte> source)
    {
        _source = source;
        _keyStrings = null;
        _escapedKeys = null;
        _keyOffsets = null;
        _keyOffsetCount = 0;
        _rows = scalar;
        _workspace = null;
        _ownedSource = null;
        _stack = [];
        _depth = 0;
        _started = true;
        _tokenType = TomlTokenType.None;
        _offset = 0;
        _currentRow = -1;
    }

    /// <summary>
    /// Gets the kind of the current token.
    /// </summary>
    /// <value>
    /// The current token kind, or <see cref="TomlTokenType.None" /> before the first or after the last token.
    /// </value>
    public readonly TomlTokenType TokenType => _tokenType;

    /// <summary>
    /// Gets the current container nesting depth.
    /// </summary>
    /// <value>
    /// The depth, where zero is the document root. A top-level table or array opens depth one; nested containers
    /// increase it further.
    /// </value>
    public readonly int CurrentDepth => _depth > 0 ? _depth - 1 : 0;

    /// <summary>
    /// Gets the flat row store the cursor walks.
    /// </summary>
    /// <value>The row store, which a pooled reader holds only until it is released.</value>
    internal readonly TomlReaderRow[] Rows => _rows;

    /// <summary>
    /// Gets the comments of the document.
    /// </summary>
    /// <value>
    /// The comments in source order, or <see langword="null" /> when the reader was not asked to record them, is not
    /// pooled, or has been released.
    /// </value>
    internal readonly List<TomlCommentSpan>? Comments => _workspace?.Comments;

    /// <summary>
    /// Decodes the text of a comment.
    /// </summary>
    /// <param name="comment">The comment.</param>
    /// <returns>The text after the comment's <c>#</c>.</returns>
    internal readonly string GetCommentText(TomlCommentSpan comment) =>
        Encoding.UTF8.GetString(_source.Slice(comment.Start, comment.Length));

    /// <summary>
    /// Gets the row index of the value the current token belongs to, so a subtree can be copied out of the store.
    /// </summary>
    /// <value>The current value's row index, or <c>-1</c> before the first token.</value>
    internal readonly int CurrentRowIndex => _currentRow;

    /// <summary>
    /// Gets the number of members of the table, or of elements of the array, whose start token the reader is on.
    /// </summary>
    /// <value>
    /// The child count of the current <see cref="TomlTokenType.StartTable" /> or
    /// <see cref="TomlTokenType.StartArray" /> token's container; meaningless on any other token.
    /// </value>
    internal readonly int ChildCount => _rows[_currentRow].ChildCount;

    /// <summary>
    /// Returns a garbage-collected copy of the source, creating it once and reusing it for every subtree document
    /// materialized from this read.
    /// </summary>
    /// <returns>The owned source copy, whose offsets match the shared row store.</returns>
    /// <remarks>
    /// A subtree document needs to retain the source for on-demand string decoding, but the reader holds it only as a
    /// span; this materializes a single shared copy so binding many element-typed members does not copy per element.
    /// </remarks>
    internal byte[] GetOwnedSource() =>
        _ownedSource ??= _source.ToArray();

    /// <summary>
    /// Returns the key under which a row of the store sits in its parent table.
    /// </summary>
    /// <param name="row">The row index, which a key must name.</param>
    /// <returns>The key's text.</returns>
    /// <remarks>
    /// A reader that decoded every key returns the one decoded; a pooled reader decodes the key through the parse's key
    /// cache, so that the rows a repeated key names share one string, as they do when every key is decoded.
    /// </remarks>
    internal readonly string GetKeyString(int row) =>
        _keyStrings is { } keyStrings
            ? keyStrings[row]!
            : _workspace!.Keys.GetString(_rows[row].GetKey(_source, _escapedKeys));

    /// <summary>
    /// Attempts to get the UTF-8 bytes of the current property name, so that a consumer can match it against the names
    /// it knows without decoding it.
    /// </summary>
    /// <param name="utf8Name">
    /// When this method returns <see langword="true" />, the UTF-8 encoding of the text <see cref="GetString" />
    /// returns for the property name; otherwise, an empty span.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the current token is a <see cref="TomlTokenType.PropertyName" />; otherwise,
    /// <see langword="false" />.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The bytes are the key as the source spells it when the key has no escapes, which a bare or literal key always
    /// is, and otherwise the UTF-8 bytes of the key's decoded text, so they always equal the encoding of the decoded
    /// name: two names are equal exactly when their bytes are. They remain valid while the reader is positioned on the
    /// property name, and no longer than the reader.
    /// </para>
    /// <para>
    /// A binder calls it on a <see cref="TomlTokenType.PropertyName" /> token to look the member up by bytes, and calls
    /// <see cref="GetString" /> only when it needs the name as text - a key no member matches, an error message, or a
    /// lookup that must ignore case beyond ASCII. Reading the name this way decodes nothing and allocates nothing,
    /// where <see cref="GetString" /> decodes each distinct key once per parse.
    /// </para>
    /// </remarks>
    internal readonly bool TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8Name)
    {
        if (_tokenType != TomlTokenType.PropertyName)
        {
            utf8Name = default;
            return false;
        }

        utf8Name = _rows[_currentRow].GetKey(_source, _escapedKeys);
        return true;
    }

    /// <summary>
    /// Positions a reader over a store of one scalar row on that row, as the token of the value it holds.
    /// </summary>
    /// <remarks>
    /// The token is the one <see cref="Read" /> emits for the same row of a parsed document's store: the row's token
    /// type, where the value begins, and the row itself.
    /// </remarks>
    internal void PositionOnScalar()
    {
        ref readonly TomlReaderRow row = ref _rows[0];
        SetToken(row.TokenType, row.Offset, 0);
    }

    /// <summary>
    /// Returns a pooled reader's buffers to the shared pools and its builder to the calling thread, after which the
    /// reader must not be used.
    /// </summary>
    /// <remarks>
    /// The caller releases the reader once, in a <see langword="finally" /> block, so the buffers go back whether or
    /// not the read succeeds. Releasing a reader that owns its buffers, or one already released, has no effect.
    /// </remarks>
    internal void Release()
    {
        if (_workspace is not { } workspace)
            return;

        _workspace = null;
        _rows = [];
        workspace.ReturnFrames(_stack);
        _stack = [];
        workspace.Return();
    }

    /// <summary>
    /// Records the source position of the current token on a binding failure, setting the byte offset, line number, and
    /// column number of the supplied exception when it does not already carry a position.
    /// </summary>
    /// <param name="exception">The exception to annotate with the current token's position.</param>
    /// <remarks>
    /// The guard on an existing offset ensures the innermost converter - closest to the offending value - wins as the
    /// exception unwinds through the enclosing container converters. The line and column count UTF-8 bytes, matching
    /// <see cref="TomlFormatException" />.
    /// </remarks>
    internal readonly void StampPosition(TomlSerializationException exception)
    {
        if (exception.Offset is not null || _tokenType == TomlTokenType.None)
            return;

        (int line, int column) = Locate(_offset);
        exception.Offset = _offset;
        exception.LineNumber = line;
        exception.ColumnNumber = column;
    }

    /// <summary>
    /// Adds what a container knows of a binding failure inside it, the path segment and, unless an inner container
    /// already gave one, the position, as the exception passes.
    /// </summary>
    /// <param name="exception">The exception to annotate.</param>
    /// <param name="segment">The key or index of the value that could not be read.</param>
    /// <returns>
    /// Always <see langword="false" />, so that an exception filter that calls this method handles nothing.
    /// </returns>
    /// <remarks>
    /// <see cref="TomlSerializationException.PrependPath" /> says why this is called from an exception filter.
    /// </remarks>
    internal readonly bool LocateFailure(TomlSerializationException exception, string segment)
    {
        StampPosition(exception);
        return exception.PrependPath(segment);
    }

    /// <summary>
    /// Creates a <see cref="TomlFormatException" /> positioned at the current token, for a document that is valid TOML
    /// but cannot be read into the form a consumer requires.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    /// The position is the current token's. For a <see cref="TomlTokenType.PropertyName" /> it is where the key starts,
    /// the first segment of a dotted key, when the reader recorded key offsets; otherwise it is where the entry's node
    /// begins, which for a key/value pair is its value.
    /// </remarks>
    internal readonly TomlFormatException CreateFormatException(string message)
    {
        if (_tokenType == TomlTokenType.PropertyName)
            return CreatePropertyNameFormatException(_currentRow, message);

        (int line, int column) = Locate(_offset);
        return new TomlFormatException(message, line, column, _offset);
    }

    /// <summary>
    /// Creates a <see cref="TomlFormatException" /> positioned at the property name of a row of the store, as
    /// <see cref="CreateFormatException" /> positions one when the reader is on that property name, for a consumer that
    /// reads the rows without moving the reader.
    /// </summary>
    /// <param name="row">The index of the row, which a key names.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The exception to throw.</returns>
    /// <remarks>
    /// The position is where the key starts, the first segment of a dotted key, when the reader recorded key offsets;
    /// otherwise it is where the row's node begins, which for a key/value pair is its value.
    /// </remarks>
    internal readonly TomlFormatException CreatePropertyNameFormatException(int row, string message)
    {
        int offset = _rows[row].Offset;
        if (_keyOffsets is not null && row < _keyOffsetCount && _keyOffsets[row] >= 0)
            offset = _keyOffsets[row];

        (int line, int column) = Locate(offset);
        return new TomlFormatException(message, line, column, offset);
    }

    /// <summary>
    /// Decodes the text of a string scalar row of the store.
    /// </summary>
    /// <param name="row">The index of the row, which must hold a string scalar.</param>
    /// <returns>The string's text, decoded from the source as <see cref="GetString" /> decodes it.</returns>
    internal readonly string GetStringOfRow(int row)
    {
        ref readonly TomlReaderRow scalar = ref _rows[row];
        return Utf8TomlReader.DecodeString(_source.Slice(scalar.StringContentStart, scalar.StringContentLength), scalar.StringHasEscapes);
    }

    /// <summary>
    /// Computes the line and column of a byte offset in the source.
    /// </summary>
    /// <param name="offset">The zero-based byte offset.</param>
    /// <returns>
    /// The 1-based line, and the 1-based column within it, which counts UTF-8 bytes, matching
    /// <see cref="TomlFormatException" />.
    /// </returns>
    private readonly (int Line, int Column) Locate(int offset)
    {
        int line = 1;
        int lineStart = 0;
        int limit = Math.Min(offset, _source.Length);
        for (int i = 0; i < limit; i++)
        {
            if (_source[i] == (byte)'\n')
            {
                line++;
                lineStart = i + 1;
            }
        }

        return (line, offset - lineStart + 1);
    }

    /// <summary>
    /// Advances the reader to the next token.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when a token was read; <see langword="false" /> at the end of the document.
    /// </returns>
    public bool Read()
    {
        if (!_started)
        {
            _started = true;
            Enter(0);
            return true;
        }

        if (_depth == 0)
        {
            _tokenType = TomlTokenType.None;
            return false;
        }

        int top = _depth - 1;
        int container = _stack[top].Container;

        if (_rows[container].Kind == TomlReaderNodeKind.Table)
        {
            if (_stack[top].AwaitingValue)
            {
                _stack[top].AwaitingValue = false;
                EmitValue(_stack[top].CurrentChild);
                return true;
            }

            int next = _stack[top].CurrentChild < 0 ? _rows[container].FirstChild : _rows[_stack[top].CurrentChild].NextSibling;
            if (next >= 0)
            {
                _stack[top].CurrentChild = next;
                SetToken(TomlTokenType.PropertyName, _rows[next].Offset, next);
                _stack[top].AwaitingValue = true;
                return true;
            }

            SetToken(TomlTokenType.EndTable, _rows[container].Offset, container);
            _depth--;
            return true;
        }

        int nextElement = _stack[top].CurrentChild < 0 ? _rows[container].FirstChild : _rows[_stack[top].CurrentChild].NextSibling;
        if (nextElement >= 0)
        {
            _stack[top].CurrentChild = nextElement;
            EmitValue(nextElement);
            return true;
        }

        SetToken(TomlTokenType.EndArray, _rows[container].Offset, container);
        _depth--;
        return true;
    }

    /// <summary>
    /// Reads the current token as UTF-8 text.
    /// </summary>
    /// <returns>The string value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.String" /> or
    /// <see cref="TomlTokenType.PropertyName" />.
    /// </exception>
    public readonly string GetString()
    {
        if (_tokenType == TomlTokenType.PropertyName)
            return GetKeyString(_currentRow);

        if (_tokenType == TomlTokenType.String)
            return GetStringOfRow(_currentRow);

        throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);
    }

    /// <summary>
    /// Attempts to get the UTF-8 bytes of the current string token's text as the source holds them, which it does when
    /// the string has no escapes.
    /// </summary>
    /// <param name="utf8Text">
    /// When this method returns <see langword="true" />, the string's content bytes, which <see cref="GetString" />
    /// decodes as UTF-8 to give its text; otherwise, an empty span.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the current token is a <see cref="TomlTokenType.String" /> with no escapes;
    /// otherwise, <see langword="false" />, including for a property name.
    /// </returns>
    /// <remarks>
    /// A literal string never holds escapes, and a basic string holds none unless it has a backslash. The content of a
    /// string without escapes is its text exactly, newlines included as written, so a consumer can match it without
    /// decoding it.
    /// </remarks>
    internal readonly bool TryGetUnescapedString(out ReadOnlySpan<byte> utf8Text)
    {
        if (_tokenType == TomlTokenType.String)
        {
            ref readonly TomlReaderRow row = ref _rows[_currentRow];
            if (!row.StringHasEscapes)
            {
                utf8Text = _source.Slice(row.StringContentStart, row.StringContentLength);
                return true;
            }
        }

        utf8Text = default;
        return false;
    }

    /// <summary>
    /// Reads the current token as a 64-bit signed integer.
    /// </summary>
    /// <returns>The integer value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not an <see cref="TomlTokenType.Integer" />.
    /// </exception>
    public readonly long GetInt64() =>
        _tokenType == TomlTokenType.Integer
            ? _rows[_currentRow].AsInt64()
            : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as an IEEE 754 binary64 floating-point value.
    /// </summary>
    /// <returns>The floating-point value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.Float" />.
    /// </exception>
    /// <remarks>
    /// A float literal is rounded to binary64 as IEEE 754 conversion rounds it, so a literal beyond the binary64 range,
    /// such as <c>1e400</c>, reads as positive or negative infinity, and one too small to represent reads as zero.
    /// </remarks>
    public readonly double GetDouble() =>
        _tokenType == TomlTokenType.Float
            ? _rows[_currentRow].AsDouble()
            : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Attempts to read the current token as a decimal, parsed from the digits of the float literal in the document
    /// rather than from its binary64 value.
    /// </summary>
    /// <param name="value">When this method returns <see langword="true" />, the decimal value; otherwise zero.</param>
    /// <returns>
    /// <see langword="true" /> when the literal is finite and within the <see cref="decimal" /> range.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.Float" />.
    /// </exception>
    internal readonly bool TryGetDecimal(out decimal value)
    {
        if (_tokenType != TomlTokenType.Float)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

        // The row keeps where the literal starts; it ends at the first byte no finite float holds. An infinity or a
        // NaN leaves nothing but its sign, which is no number.
        ReadOnlySpan<byte> literal = _source[_rows[_currentRow].Offset..];
        int length = literal.IndexOfAnyExcept(s_floatBytes);
        return Utf8TomlReader.TryParseDecimal(length < 0 ? literal : literal[..length], out value);
    }

    /// <summary>
    /// Reads the current token as a Boolean.
    /// </summary>
    /// <returns>The Boolean value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.Boolean" />.
    /// </exception>
    public readonly bool GetBoolean() =>
        _tokenType == TomlTokenType.Boolean
            ? _rows[_currentRow].AsBoolean()
            : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as an offset date-time.
    /// </summary>
    /// <returns>The offset date-time value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not an <see cref="TomlTokenType.OffsetDateTime" />.
    /// </exception>
    public readonly DateTimeOffset GetDateTimeOffset() =>
        _tokenType == TomlTokenType.OffsetDateTime
            ? _rows[_currentRow].AsDateTimeOffset()
            : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as a local date-time.
    /// </summary>
    /// <returns>
    /// The local date-time value, whose <see cref="DateTime.Kind" /> is <see cref="DateTimeKind.Unspecified" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.LocalDateTime" />.
    /// </exception>
    public readonly DateTime GetDateTime() =>
        _tokenType == TomlTokenType.LocalDateTime
            ? _rows[_currentRow].AsDateTime()
            : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as a local date.
    /// </summary>
    /// <returns>The local date value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.LocalDate" />.
    /// </exception>
    public readonly DateOnly GetDateOnly() =>
        _tokenType == TomlTokenType.LocalDate
            ? _rows[_currentRow].AsDateOnly()
            : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as a local time.
    /// </summary>
    /// <returns>The local time value.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.LocalTime" />.
    /// </exception>
    public readonly TimeOnly GetTimeOnly() =>
        _tokenType == TomlTokenType.LocalTime
            ? _rows[_currentRow].AsTimeOnly()
            : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Skips the current value, including the entire subtree when the reader is positioned on a
    /// <see cref="TomlTokenType.StartTable" /> or <see cref="TomlTokenType.StartArray" />.
    /// </summary>
    /// <remarks>
    /// When the reader is positioned on a <see cref="TomlTokenType.PropertyName" />, it advances to the property's
    /// value and then skips it. When it is positioned on a container start, the reader advances to the matching
    /// <see cref="TomlTokenType.EndTable" /> or <see cref="TomlTokenType.EndArray" /> at the same depth. When it is
    /// positioned on a scalar value, the call has no effect.
    /// </remarks>
    public void Skip()
    {
        if (_tokenType == TomlTokenType.PropertyName)
            _ = Read();

        if (_tokenType is not (TomlTokenType.StartTable or TomlTokenType.StartArray))
            return;

        int depth = _depth;
        while (_depth >= depth && Read())
        {
            // Read until the matching container end returns control to the original depth.
        }
    }

    /// <summary>
    /// Emits the next token for a table value or array element: a scalar token for a scalar row, or the opening token
    /// of a nested container, which is then descended into.
    /// </summary>
    /// <param name="row">The row index of the value to emit.</param>
    private void EmitValue(int row)
    {
        if (_rows[row].Kind == TomlReaderNodeKind.Scalar)
        {
            SetToken(_rows[row].TokenType, _rows[row].Offset, row);
            return;
        }

        Enter(row);
    }

    /// <summary>
    /// Opens a container by emitting its start token and pushing a traversal frame for it onto the stack.
    /// </summary>
    /// <param name="row">The row index of the table or array to open.</param>
    private void Enter(int row)
    {
        if (_depth == _stack.Length)
            Array.Resize(ref _stack, Math.Max(_stack.Length * 2, InitialStackDepth));

        _stack[_depth] = new Frame(row);
        _depth++;

        SetToken(
            _rows[row].Kind == TomlReaderNodeKind.Table ? TomlTokenType.StartTable : TomlTokenType.StartArray,
            _rows[row].Offset,
            row);
    }

    /// <summary>
    /// Sets the current token's kind, source offset, and owning row.
    /// </summary>
    /// <param name="tokenType">The kind of the token.</param>
    /// <param name="offset">The zero-based source byte offset at which the token begins.</param>
    /// <param name="row">The row index the token belongs to.</param>
    private void SetToken(TomlTokenType tokenType, int offset, int row)
    {
        _tokenType = tokenType;
        _offset = offset;
        _currentRow = row;
    }
}
