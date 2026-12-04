// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReader.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// Provides a forward-only, source-order reader for UTF-8 TOML bytes: a <see langword="ref struct" /> that holds the
/// input span and scans it incrementally. Each <see cref="Read" /> advances to the next lexical token in document
/// order - for example <c>[server.tls]</c> surfaces as <see cref="TomlTokenType.TableHeader" /> followed by a
/// <see cref="TomlTokenType.Key" /> per dotted segment, and <c>ports = [1, 2]</c> as a key, then
/// <see cref="TomlTokenType.StartArray" />, two integers, and <see cref="TomlTokenType.EndArray" />.
/// </summary>
/// <remarks>
/// <para>
/// The reader validates lexical well-formedness only: UTF-8 validity, string termination and escapes, number and
/// date-time grammar, newline discipline, control characters, the bracket nesting bound, and the grammar features gated
/// by <see cref="TomlSpecVersion" />. It enforces no structural semantics - duplicate keys, table redefinition,
/// dotted-key rules, arrays of tables, and inline-table closedness are whole-document rules applied by the parsing
/// entry points (<c>TomlSerializer</c>, <c>TomlNode.Parse</c>, <c>TomlDocument.Parse</c>, and the binding cursor
/// <see cref="TomlDocumentReader" />). A document can therefore read cleanly here and still be rejected by those
/// surfaces, and lexical errors are raised from <see cref="Read" /> as scanning reaches them, not from the constructor.
/// </para>
/// <para>
/// Scalar values are validated and decoded as part of <see cref="Read" /> - a malformed number or date-time raises
/// <see cref="TomlFormatException" /> from <see cref="Read" /> even when the consumer never asks for the value - and
/// the typed accessors return the decoded result. String content is the exception: <see cref="Read" /> validates it in
/// place, and <see cref="GetString" /> materializes the string on demand from <see cref="ValueSpan" />.
/// </para>
/// <para>
/// All positions - <see cref="TokenStartIndex" />, <see cref="ColumnNumber" />, and the positions carried by thrown
/// <see cref="TomlFormatException" /> instances - are byte-true offsets into the UTF-8 source.
/// </para>
/// <example>
/// <code language="csharp">
///<![CDATA[
/// // Lex "port = 8080" into a key token followed by an integer token.
/// var reader = new Utf8TomlReader("port = 8080"u8);
///
/// while (reader.Read())
/// {
///     if (reader.TokenType == TomlTokenType.Key)
///         Console.Write($"{reader.GetString()} = ");
///     else if (reader.TokenType == TomlTokenType.Integer)
///         Console.WriteLine(reader.GetInt64());
/// }
///]]>
/// </code>
/// </example>
/// </remarks>
public ref partial struct Utf8TomlReader
{
    /// <summary>The number of 100-nanosecond ticks in one second.</summary>
    private const long TicksPerSecond = 10_000_000L;

    /// <summary>The number of bytes of a key, a string or a comment that the scanner tests one at a time before it hands the rest of a longer run to a vectorized search.</summary>
    private const int ScalarRunLength = 16;

    /// <summary>The bytes below 64 that a bare key may hold, as the low mask of <see cref="IsInByteMasks" />: the hyphen and the digits, the bytes of <see cref="s_bareKeyBytes" /> below 64.</summary>
    internal const ulong BareKeyBytesLow = (1UL << '-') | (0x3FFUL << '0');

    /// <summary>The bytes from 64 to 127 that a bare key may hold, as the high mask of <see cref="IsInByteMasks" />: the letters and the underscore.</summary>
    internal const ulong BareKeyBytesHigh = (0x3FF_FFFFUL << ('A' - 64)) | (1UL << ('_' - 64)) | (0x3FF_FFFFUL << ('a' - 64));

    /// <summary>The bytes a bare key may hold: the ASCII letters and digits, the underscore, and the hyphen.</summary>
    private static readonly SearchValues<byte> s_bareKeyBytes =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-"u8);

    /// <summary>The UTF-8 source bytes being lexed.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The TOML specification version whose grammar features the reader enforces.</summary>
    private readonly TomlSpecVersion _specVersion;

    /// <summary>The maximum nesting depth of arrays and inline tables the reader will accept.</summary>
    private readonly int _maxDepth;

    /// <summary>Whether the supplied bytes contain the final block of the document, so that running out of input mid-token is an error rather than a request for more data.</summary>
    private readonly bool _isFinalBlock;

    /// <summary>Whether the reader is still positioned at the document start, where a byte-order mark may be skipped.</summary>
    private bool _atStart;

    /// <summary>Whether the last failed read stopped because the buffer ended mid-token and more data may follow, signaling <see cref="Read" /> to restore the pre-read snapshot.</summary>
    private bool _needMoreData;

    /// <summary>The cursor position within <see cref="_source" />.</summary>
    private int _pos;

    /// <summary>The current 1-based source line.</summary>
    private int _line;

    /// <summary>The byte offset at which the current line begins, used to derive the column as <c>_pos - _lineStart + 1</c>.</summary>
    private int _lineStart;

    /// <summary>The lexical context the next <see cref="Read" /> resumes from.</summary>
    private TomlScanState _state;

    /// <summary>The container context stack, one bit per open array or inline table from the outermost up: a set bit is an inline table, a clear bit an array. The nesting bound never exceeds <see cref="TomlLimits.AbsoluteMaxDepth" />, 64, so the whole stack fits the 64 bits and pushing allocates nothing.</summary>
    private ulong _containers;

    /// <summary>The number of open containers on <see cref="_containers" />.</summary>
    private int _containerCount;

    /// <summary>Whether the cursor inside an inline table sits immediately after a value separator comma, which strict TOML v1.0.0 forbids from being followed by the closing brace.</summary>
    private bool _inlineAfterComma;

    /// <summary>Whether the header being lexed is an <c>[[array-of-tables]]</c> header, requiring a double closing bracket.</summary>
    private bool _headerIsArray;

    /// <summary>The kind of the current token.</summary>
    private TomlTokenType _tokenType;

    /// <summary>The byte offset at which the current token begins, including any delimiters.</summary>
    private int _tokenStart;

    /// <summary>The 1-based line on which the current token begins.</summary>
    private int _tokenLine;

    /// <summary>The 1-based byte column at which the current token begins.</summary>
    private int _tokenColumn;

    /// <summary>The byte offset at which the current token's raw text content begins (inside any delimiters).</summary>
    private int _valueStart;

    /// <summary>The byte length of the current token's raw text content.</summary>
    private int _valueLength;

    /// <summary>Whether the current string token contains escape sequences or line-ending backslashes that <see cref="GetString" /> must resolve.</summary>
    private bool _hasEscapes;

    /// <summary>Whether the current <see cref="TomlTokenType.Key" /> token is the final segment of its dotted path.</summary>
    private bool _isFinalKeySegment;

    /// <summary>How <see cref="GetString" /> decodes the current text token.</summary>
    private TomlScalarTextKind _textKind;

    /// <summary>The decoded value of the current <see cref="TomlTokenType.Integer" /> token.</summary>
    private long _longValue;

    /// <summary>The decoded value of the current <see cref="TomlTokenType.Float" /> token.</summary>
    private double _doubleValue;

    /// <summary>The decoded value of the current <see cref="TomlTokenType.Boolean" /> token.</summary>
    private bool _boolValue;

    /// <summary>The decoded value of the current <see cref="TomlTokenType.OffsetDateTime" /> token.</summary>
    private DateTimeOffset _dateTimeOffsetValue;

    /// <summary>The decoded value of the current <see cref="TomlTokenType.LocalDateTime" /> token.</summary>
    private DateTime _dateTimeValue;

    /// <summary>The decoded value of the current <see cref="TomlTokenType.LocalDate" /> token.</summary>
    private DateOnly _dateOnlyValue;

    /// <summary>The decoded value of the current <see cref="TomlTokenType.LocalTime" /> token.</summary>
    private TimeOnly _timeOnlyValue;

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlReader" /> struct over the supplied bytes, enforcing strict
    /// TOML v1.0.0.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    public Utf8TomlReader(ReadOnlySpan<byte> utf8Toml)
        : this(utf8Toml, default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlReader" /> struct over the supplied sequence, enforcing
    /// strict TOML v1.0.0.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <remarks>
    /// A single-segment sequence is read in place; a multi-segment sequence is copied once into a contiguous buffer
    /// before reading.
    /// </remarks>
    public Utf8TomlReader(in System.Buffers.ReadOnlySequence<byte> utf8Toml)
        : this(utf8Toml, default)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlReader" /> struct over the supplied bytes using the
    /// supplied options, skipping a leading byte-order mark when present.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <param name="options">
    /// The reader options controlling the specification version and maximum bracket nesting depth.
    /// </param>
    /// <remarks>
    /// A <see cref="TomlReaderOptions.MaxDepth" /> of zero or less selects the default maximum depth of 64, and a
    /// larger value is clamped to the hard ceiling of 64; input nested deeper than the effective limit throws
    /// <see cref="TomlFormatException" />.
    /// </remarks>
    public Utf8TomlReader(ReadOnlySpan<byte> utf8Toml, TomlReaderOptions options)
        : this(utf8Toml, isFinalBlock: true, new TomlReaderState(options))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlReader" /> struct over the supplied sequence using the
    /// supplied options.
    /// </summary>
    /// <param name="utf8Toml">The UTF-8 TOML source bytes.</param>
    /// <param name="options">
    /// The reader options controlling the specification version and maximum bracket nesting depth.
    /// </param>
    /// <remarks>
    /// A single-segment sequence is read in place; a multi-segment sequence is copied once into a contiguous buffer
    /// before reading.
    /// </remarks>
    public Utf8TomlReader(in System.Buffers.ReadOnlySequence<byte> utf8Toml, TomlReaderOptions options)
        : this(GetSpan(utf8Toml), isFinalBlock: true, new TomlReaderState(options))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlReader" /> struct over one block of a document, resuming
    /// from the state captured at the end of the previous block.
    /// </summary>
    /// <param name="utf8Toml">
    /// The unconsumed bytes carried over from the previous block plus the newly arrived data.
    /// </param>
    /// <param name="isFinalBlock">
    /// <see langword="true" /> when no further data follows this block; <see langword="false" /> to make
    /// <see cref="Read" /> return <see langword="false" /> instead of throwing when the buffer ends mid-token.
    /// </param>
    /// <param name="state">
    /// The continuation state: a new <see cref="TomlReaderState" /> for the first block, or the previous reader's
    /// <see cref="CurrentState" /> thereafter.
    /// </param>
    public Utf8TomlReader(ReadOnlySpan<byte> utf8Toml, bool isFinalBlock, TomlReaderState state)
    {
        _source = utf8Toml;
        _isFinalBlock = isFinalBlock;
        _specVersion = state.Options.SpecVersion;
        _maxDepth = state.Options.MaxDepth <= 0 ? TomlLimits.AbsoluteMaxDepth : Math.Min(state.Options.MaxDepth, TomlLimits.AbsoluteMaxDepth);
        _state = state._scanState;
        _containers = state._containers;
        _containerCount = state._containerCount;
        _inlineAfterComma = state._inlineAfterComma;
        _headerIsArray = state._headerIsArray;
        _line = state._linesRead + 1;
        _lineStart = -state._bytesInLine;
        _atStart = !state._pastStart;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Utf8TomlReader" /> struct over one block of a document supplied as
    /// a sequence, resuming from the state captured at the end of the previous block.
    /// </summary>
    /// <param name="utf8Toml">
    /// The unconsumed bytes carried over from the previous block plus the newly arrived data.
    /// </param>
    /// <param name="isFinalBlock">
    /// <see langword="true" /> when no further data follows this block; <see langword="false" /> to make
    /// <see cref="Read" /> return <see langword="false" /> instead of throwing when the buffer ends mid-token.
    /// </param>
    /// <param name="state">
    /// The continuation state: a new <see cref="TomlReaderState" /> for the first block, or the previous reader's
    /// <see cref="CurrentState" /> thereafter.
    /// </param>
    /// <remarks>
    /// A single-segment sequence is read in place; a multi-segment sequence is copied once into a contiguous buffer
    /// before reading.
    /// </remarks>
    public Utf8TomlReader(in System.Buffers.ReadOnlySequence<byte> utf8Toml, bool isFinalBlock, TomlReaderState state)
        : this(GetSpan(utf8Toml), isFinalBlock, state)
    {
    }

    /// <summary>
    /// Gets the number of bytes of the current block the reader has fully processed.
    /// </summary>
    /// <value>
    /// The byte count. Because the reader consumes input only in whole tokens, the caller carries the bytes from this
    /// offset onward into the next block's buffer when resuming.
    /// </value>
    public readonly long BytesConsumed => _pos;

    /// <summary>
    /// Gets the 1-based byte column at which the current token begins.
    /// </summary>
    /// <value>The token's source column, counted in bytes from the start of its line.</value>
    public readonly int ColumnNumber => _tokenColumn;

    /// <summary>
    /// Gets the current bracket nesting depth: the number of arrays and inline tables open around the current token.
    /// </summary>
    /// <value>
    /// The depth, where zero is outside any value. A <see cref="TomlTokenType.StartArray" /> or
    /// <see cref="TomlTokenType.StartInlineTable" /> token reports the depth of its enclosing context, and the matching
    /// end token likewise.
    /// </value>
    /// <remarks>
    /// The depth counts only lexical bracket nesting. <c>[table]</c> and <c>[[array-of-tables]]</c> headers describe
    /// structural - not lexical - nesting, so they do not contribute; the normalized
    /// <see cref="TomlDocumentReader.CurrentDepth" /> reflects them instead.
    /// </remarks>
    public readonly int CurrentDepth
    {
        get
        {
            int depth = _containerCount;
            if (_tokenType is TomlTokenType.StartArray or TomlTokenType.StartInlineTable)
                depth--;
            return depth;
        }
    }

    /// <summary>
    /// Gets the resumable state to construct the next block's reader from.
    /// </summary>
    /// <value>The continuation state capturing the grammar context, line counter, and options.</value>
    public readonly TomlReaderState CurrentState =>
        new(new TomlReaderOptions { SpecVersion = _specVersion, MaxDepth = _maxDepth })
        {
            _scanState = _state,
            _containers = _containers,
            _containerCount = _containerCount,
            _inlineAfterComma = _inlineAfterComma,
            _headerIsArray = _headerIsArray,
            _linesRead = _line - 1,
            _bytesInLine = _pos - _lineStart,
            _pastStart = !_atStart,
        };

    /// <summary>
    /// Gets a value indicating whether the current string token contains escape sequences or line-ending backslashes,
    /// so that <see cref="GetString" /> cannot return the raw bytes by direct transcoding.
    /// </summary>
    /// <value><see langword="true" /> when decoding must resolve escapes.</value>
    public readonly bool HasEscapes => _hasEscapes;

    /// <summary>
    /// Gets a value indicating whether the supplied bytes contain the final block of the document.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when running out of input mid-token is an error; <see langword="false" /> when
    /// <see cref="Read" /> instead returns <see langword="false" /> and the caller supplies more data.
    /// </value>
    public readonly bool IsFinalBlock => _isFinalBlock;

    /// <summary>
    /// Gets a value indicating whether the current <see cref="TomlTokenType.Key" /> token is the final segment of its
    /// dotted path.
    /// </summary>
    /// <value>
    /// <see langword="true" /> when no further <see cref="TomlTokenType.Key" /> segment follows in the same header or
    /// key/value path.
    /// </value>
    public readonly bool IsFinalKeySegment => _isFinalKeySegment;

    /// <summary>
    /// Gets the 1-based line on which the current token begins.
    /// </summary>
    /// <value>The token's source line.</value>
    public readonly int LineNumber => _tokenLine;

    /// <summary>
    /// Gets the byte offset at which the current token begins, including any delimiters.
    /// </summary>
    /// <value>The zero-based byte offset of the token within the source.</value>
    public readonly int TokenStartIndex => _tokenStart;

    /// <summary>
    /// Gets the kind of the current token.
    /// </summary>
    /// <value>
    /// The current token kind, or <see cref="TomlTokenType.None" /> before the first or after the last token.
    /// </value>
    public readonly TomlTokenType TokenType => _tokenType;

    /// <summary>
    /// Gets the raw UTF-8 bytes of the current token's text content, excluding delimiters.
    /// </summary>
    /// <value>
    /// The content slice: the text inside a string's quotes (with a multi-line string's leading newline already
    /// trimmed), the characters of a bare key, the bytes after a comment's <c>#</c>, or the full token text of a scalar
    /// literal. Empty for structural tokens.
    /// </value>
    public readonly ReadOnlySpan<byte> ValueSpan => _source.Slice(_valueStart, _valueLength);

    /// <summary>
    /// Gets the UTF-8 source bytes the reader lexes.
    /// </summary>
    /// <value>The source, into which <see cref="ValueStart" /> and <see cref="TokenStartIndex" /> are offsets.</value>
    internal readonly ReadOnlySpan<byte> Source => _source;

    /// <summary>
    /// Gets the byte offset into the source at which the current token's raw text content begins, inside any
    /// delimiters.
    /// </summary>
    /// <value>The content start offset, paired with <see cref="ValueLength" /> to slice the source on demand.</value>
    internal readonly int ValueStart => _valueStart;

    /// <summary>
    /// Gets the byte length of the current token's raw text content, excluding delimiters.
    /// </summary>
    /// <value>The content length, paired with <see cref="ValueStart" /> to slice the source on demand.</value>
    internal readonly int ValueLength => _valueLength;

    /// <summary>
    /// Gets the byte at the cursor.
    /// </summary>
    /// <value>The current byte.</value>
    private readonly byte Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _source[_pos];
    }

    /// <summary>
    /// Gets a value indicating whether the cursor is at the end of the source.
    /// </summary>
    /// <value><see langword="true" /> when no bytes remain.</value>
    private readonly bool Eof
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _pos >= _source.Length;
    }

    /// <summary>
    /// Reads the current token as a Boolean.
    /// </summary>
    /// <returns>The Boolean value decoded during <see cref="Read" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.Boolean" />.
    /// </exception>
    public readonly bool GetBoolean() =>
        _tokenType == TomlTokenType.Boolean ? _boolValue : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as a comment, returning the text after the <c>#</c> to the end of the line.
    /// </summary>
    /// <returns>The comment text, excluding the leading <c>#</c>.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.Comment" />.
    /// </exception>
    public readonly string GetComment() =>
        _tokenType == TomlTokenType.Comment ? Encoding.UTF8.GetString(ValueSpan) : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as a local date.
    /// </summary>
    /// <returns>The local date value decoded during <see cref="Read" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.LocalDate" />.
    /// </exception>
    public readonly DateOnly GetDateOnly() =>
        _tokenType == TomlTokenType.LocalDate ? _dateOnlyValue : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as a local date-time.
    /// </summary>
    /// <returns>
    /// The local date-time value decoded during <see cref="Read" />, whose <see cref="DateTime.Kind" /> is
    /// <see cref="DateTimeKind.Unspecified" />.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.LocalDateTime" />.
    /// </exception>
    public readonly DateTime GetDateTime() =>
        _tokenType == TomlTokenType.LocalDateTime ? _dateTimeValue : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as an offset date-time.
    /// </summary>
    /// <returns>The offset date-time value decoded during <see cref="Read" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not an <see cref="TomlTokenType.OffsetDateTime" />.
    /// </exception>
    public readonly DateTimeOffset GetDateTimeOffset() =>
        _tokenType == TomlTokenType.OffsetDateTime ? _dateTimeOffsetValue : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as an IEEE 754 binary64 floating-point value.
    /// </summary>
    /// <returns>The floating-point value decoded during <see cref="Read" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.Float" />.
    /// </exception>
    /// <remarks>
    /// A float literal is rounded to binary64 as IEEE 754 conversion rounds it, so a literal beyond the binary64 range,
    /// such as <c>1e400</c>, reads as positive or negative infinity, and one too small to represent reads as zero.
    /// </remarks>
    public readonly double GetDouble() =>
        _tokenType == TomlTokenType.Float ? _doubleValue : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token as a 64-bit signed integer.
    /// </summary>
    /// <returns>The integer value decoded during <see cref="Read" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not an <see cref="TomlTokenType.Integer" />.
    /// </exception>
    public readonly long GetInt64() =>
        _tokenType == TomlTokenType.Integer ? _longValue : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Reads the current token's text as a string, decoding escape sequences when present.
    /// </summary>
    /// <returns>The decoded string value of a string, key, or comment token.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.String" />, <see cref="TomlTokenType.Key" />, or
    /// <see cref="TomlTokenType.Comment" />.
    /// </exception>
    public readonly string GetString()
    {
        if (_textKind == TomlScalarTextKind.None)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

        if (!_hasEscapes)
            return Encoding.UTF8.GetString(ValueSpan);

        return DecodeEscapedString(ValueSpan);
    }

    /// <summary>
    /// Reads the current token as a local time.
    /// </summary>
    /// <returns>The local time value decoded during <see cref="Read" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.LocalTime" />.
    /// </exception>
    public readonly TimeOnly GetTimeOnly() =>
        _tokenType == TomlTokenType.LocalTime ? _timeOnlyValue : throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

    /// <summary>
    /// Advances the reader to the next token.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when a token was read; <see langword="false" /> at the end of the document, or - when
    /// <see cref="IsFinalBlock" /> is <see langword="false" /> - when the buffer ends mid-token and the caller must
    /// supply more data before retrying.
    /// </returns>
    /// <exception cref="TomlFormatException">Thrown when the source is not lexically valid TOML.</exception>
    /// <remarks>
    /// When the method returns <see langword="false" /> on a non-final block, the reader is restored to its state
    /// before the call: <see cref="BytesConsumed" /> covers only fully tokenized input, and the caller resumes by
    /// constructing a new reader over the remaining bytes plus new data, passing <see cref="CurrentState" />.
    /// </remarks>
    public bool Read()
    {
        // Every point that reports a token cut short by the end of the buffer requires a non-final block, so a final
        // block never rewinds: it is read without the copy of the whole reader the rewind needs.
        if (_isFinalBlock)
            return ReadCore();

        Utf8TomlReader snapshot = this;
        if (ReadCore())
            return true;

        // A mid-token end of buffer rewinds wholly, so the incomplete token is re-scanned from the next block.
        if (_needMoreData)
            this = snapshot;

        return false;
    }

    /// <summary>
    /// Skips the current value in source order.
    /// </summary>
    /// <remarks>
    /// When the reader is positioned on a <see cref="TomlTokenType.Key" />, it advances over the remaining key segments
    /// onto the value and then skips it, finishing on the value's last token. When it is positioned on a
    /// <see cref="TomlTokenType.StartArray" /> or <see cref="TomlTokenType.StartInlineTable" />, it advances to the
    /// matching end token, reading - and lexically validating - everything in between. On any other token the call has
    /// no effect.
    /// </remarks>
    /// <exception cref="TomlFormatException">Thrown when the skipped source is not lexically valid TOML.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when <see cref="IsFinalBlock" /> is <see langword="false" />; use <see cref="TrySkip" /> on partial data.
    /// </exception>
    public void Skip()
    {
        if (!_isFinalBlock)
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderSkipPartial);

        if (TokenType == TomlTokenType.Key)
        {
            while (!_isFinalKeySegment)
                _ = Read();
            _ = Read();
        }

        if (TokenType is not (TomlTokenType.StartArray or TomlTokenType.StartInlineTable))
            return;

        int depth = _containerCount;
        while (_containerCount >= depth && Read())
        {
            // Read until the matching container end returns control to the original depth.
        }
    }

    /// <summary>
    /// Attempts to skip the current value in source order.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the value was skipped; <see langword="false" /> when the buffer ends inside the
    /// value on a non-final block, in which case the reader is restored to its position before the call.
    /// </returns>
    /// <remarks>
    /// On the final block the method behaves exactly like <see cref="Skip" /> and always returns
    /// <see langword="true" />; lexically invalid skipped source still raises <see cref="TomlFormatException" />.
    /// </remarks>
    /// <exception cref="TomlFormatException">Thrown when the skipped source is not lexically valid TOML.</exception>
    public bool TrySkip()
    {
        if (_isFinalBlock)
        {
            Skip();
            return true;
        }

        Utf8TomlReader restore = this;

        if (TokenType == TomlTokenType.Key)
        {
            while (!_isFinalKeySegment)
            {
                if (!Read())
                {
                    this = restore;
                    return false;
                }
            }

            if (!Read())
            {
                this = restore;
                return false;
            }
        }

        if (TokenType is not (TomlTokenType.StartArray or TomlTokenType.StartInlineTable))
            return true;

        int depth = _containerCount;
        while (_containerCount >= depth)
        {
            if (!Read())
            {
                this = restore;
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Compares the current string or key token to the supplied UTF-8 text without allocating when the token is
    /// escape-free.
    /// </summary>
    /// <param name="utf8Text">The UTF-8 text to compare against the decoded token text.</param>
    /// <returns><see langword="true" /> when the decoded token text equals <paramref name="utf8Text" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.String" /> or <see cref="TomlTokenType.Key" />.
    /// </exception>
    public readonly bool ValueTextEquals(ReadOnlySpan<byte> utf8Text)
    {
        if (_tokenType is not (TomlTokenType.String or TomlTokenType.Key))
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

        if (!_hasEscapes)
            return ValueSpan.SequenceEqual(utf8Text);

        // The escaped path must decode, but the comparison re-encodes into a stack or rented buffer instead of
        // allocating a second byte array for the round-trip.
        string decoded = GetString();
        int count = Encoding.UTF8.GetByteCount(decoded);
        if (count != utf8Text.Length)
            return false;

        byte[]? rented = count > 256 ? ArrayPool<byte>.Shared.Rent(count) : null;
        Span<byte> buffer = rented is null ? stackalloc byte[256] : rented;
        int written = Encoding.UTF8.GetBytes(decoded, buffer);
        bool equal = utf8Text.SequenceEqual(buffer[..written]);

        if (rented is not null)
            ArrayPool<byte>.Shared.Return(rented);

        return equal;
    }

    /// <summary>
    /// Compares the current string or key token to the supplied text.
    /// </summary>
    /// <param name="text">The text to compare against the decoded token text.</param>
    /// <returns><see langword="true" /> when the decoded token text equals <paramref name="text" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.String" /> or <see cref="TomlTokenType.Key" />.
    /// </exception>
    /// <remarks>
    /// A <see langword="null" /> <paramref name="text" /> compares as empty.
    /// </remarks>
    public readonly bool ValueTextEquals(string? text) =>
        ValueTextEquals(text.AsSpan());

    /// <summary>
    /// Compares the current string or key token to the supplied text without allocating when the token is escape-free
    /// and the text is small.
    /// </summary>
    /// <param name="text">The text to compare against the decoded token text.</param>
    /// <returns><see langword="true" /> when the decoded token text equals <paramref name="text" />.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the current token is not a <see cref="TomlTokenType.String" /> or <see cref="TomlTokenType.Key" />.
    /// </exception>
    public readonly bool ValueTextEquals(ReadOnlySpan<char> text)
    {
        if (_tokenType is not (TomlTokenType.String or TomlTokenType.Key))
            throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_TomlReaderValueType);

        if (_hasEscapes)
            return GetString().AsSpan().SequenceEqual(text);

        // Every UTF-16 char yields at least one UTF-8 byte and at most three (surrogate pairs yield four for two).
        if (ValueSpan.Length < text.Length || ValueSpan.Length > text.Length * 3)
            return false;

        byte[]? rented = null;
        Span<byte> buffer = text.Length <= 85 ? stackalloc byte[256] : rented = System.Buffers.ArrayPool<byte>.Shared.Rent(text.Length * 3);
        try
        {
            int written = Encoding.UTF8.GetBytes(text, buffer);
            return ValueSpan.SequenceEqual(buffer[..written]);
        }
        finally
        {
            if (rented is not null)
                System.Buffers.ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>
    /// Creates a <see cref="TomlFormatException" /> tagged with the current token's start position, for structural
    /// errors reported by a consumer against the token it is positioned on.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <returns>The exception to throw.</returns>
    internal readonly TomlFormatException TokenError(string message) =>
        new(message, _tokenLine, _tokenColumn, _tokenStart);

    /// <summary>
    /// Returns the contiguous bytes of <paramref name="utf8Toml" />, copying only when the sequence has multiple
    /// segments.
    /// </summary>
    /// <param name="utf8Toml">The sequence to read.</param>
    /// <returns>The contiguous source bytes.</returns>
    private static ReadOnlySpan<byte> GetSpan(in System.Buffers.ReadOnlySequence<byte> utf8Toml) =>
        utf8Toml.IsSingleSegment ? utf8Toml.FirstSpan : utf8Toml.ToArray();

    /// <summary>
    /// Returns the offset of the first byte at or after <paramref name="pos" /> that is neither a space nor a tab.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="pos">The offset to skip from.</param>
    /// <returns>The offset of the first other byte, or the source's length when none follows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SkipBlanks(ReadOnlySpan<byte> source, int pos)
    {
        while ((uint)pos < (uint)source.Length && (source[pos] == (byte)' ' || source[pos] == (byte)'\t'))
            pos++;

        return pos;
    }

    /// <summary>
    /// Returns the numeric value of a hexadecimal digit byte, or <c>-1</c> when the byte is not a hex digit.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns>The hex value, or <c>-1</c>.</returns>
    private static int HexValue(byte b) =>
        b switch
        {
            >= (byte)'0' and <= (byte)'9' => b - '0',
            >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
            >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
            _ => -1,
        };

    /// <summary>
    /// Indicates whether <paramref name="b" /> is one of the ASCII bytes a pair of 64-bit masks holds.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <param name="low">The mask of the bytes below 64, bit <c>b</c> set for a byte <c>b</c> the masks hold.</param>
    /// <param name="high">
    /// The mask of the bytes from 64 to 127, bit <c>b - 64</c> set for a byte <c>b</c> the masks hold.
    /// </param>
    /// <returns><see langword="true" /> when the masks hold the byte; never for a byte of 128 or more.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsInByteMasks(byte b, ulong low, ulong high)
    {
        ulong mask = b < 64 ? low : high;
        return b < 128 && ((mask >> (b & 63)) & 1) != 0;
    }

    /// <summary>
    /// Indicates whether <paramref name="b" /> is an ASCII decimal digit.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns><see langword="true" /> when the byte is <c>0-9</c>.</returns>
    private static bool IsDigit(byte b) =>
        b is >= (byte)'0' and <= (byte)'9';

    /// <summary>
    /// Indicates whether <paramref name="b" /> ends a bare value token.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns><see langword="true" /> when the byte terminates a value.</returns>
    private static bool IsValueTerminator(byte b) =>
        b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)',' or (byte)']' or (byte)'}' or (byte)'#';

    /// <summary>
    /// Advances the cursor by one byte.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Advance() => _pos++;

    /// <summary>
    /// Indicates whether the cursor is positioned at a newline (LF or CRLF).
    /// </summary>
    /// <returns><see langword="true" /> when a newline begins at the cursor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly bool AtNewline() =>
        !Eof && (Current == (byte)'\n' || (Current == (byte)'\r' && Peek(1) == (byte)'\n'));

    /// <summary>
    /// Records the start position of the token about to be scanned and resets the per-token fields.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void BeginToken() =>
        BeginToken(_pos);

    /// <summary>
    /// Records the start position of the token about to be scanned, which is the cursor, and resets the per-token
    /// fields.
    /// </summary>
    /// <param name="pos">The cursor, passed by a caller that holds it in a local.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void BeginToken(int pos)
    {
        _tokenStart = pos;
        _tokenLine = _line;
        _tokenColumn = (pos - _lineStart) + 1;
        _hasEscapes = false;
        _isFinalKeySegment = false;
        _textKind = TomlScalarTextKind.None;
        _valueStart = pos;
        _valueLength = 0;
    }

    /// <summary>
    /// Consumes the closing bracket or brace of the container at the top of the stack and emits its end token.
    /// </summary>
    /// <param name="endToken">
    /// The <see cref="TomlTokenType.EndArray" /> or <see cref="TomlTokenType.EndInlineTable" /> token to emit.
    /// </param>
    private void CloseContainer(TomlTokenType endToken)
    {
        BeginToken();
        Advance();
        _containerCount--;
        _tokenType = endToken;
        SetValueSpan(_tokenStart, 0);
        _state = TomlScanState.AfterValue;
    }

    /// <summary>
    /// Consumes a newline (LF or CRLF) and increments the line counter.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ConsumeNewline()
    {
        if (Current == (byte)'\r')
            Advance();
        Advance();
        _line++;
        _lineStart = _pos;
    }

    /// <summary>
    /// Moves the cursor past a newline already read and counts the line.
    /// </summary>
    /// <param name="next">The offset of the byte after the newline, which begins the next line.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EndLine(int next)
    {
        _pos = next;
        _line++;
        _lineStart = next;
    }

    /// <summary>
    /// Counts the run of identical bytes <paramref name="b" /> starting at the cursor.
    /// </summary>
    /// <param name="b">The byte to count.</param>
    /// <returns>The run length.</returns>
    private readonly int CountRun(byte b)
    {
        int n = 0;
        while (_pos + n < _source.Length && _source[_pos + n] == b)
            n++;
        return n;
    }

    /// <summary>
    /// Creates a <see cref="TomlFormatException" /> tagged with the current source line, byte column, and byte offset.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <returns>The exception to throw.</returns>
    private readonly TomlFormatException Error(string message) =>
        new(message, _line, (_pos - _lineStart) + 1, _pos);

    /// <summary>
    /// Records that the buffer ended mid-token while more data may follow, so that <see cref="Read" /> restores the
    /// pre-read snapshot.
    /// </summary>
    /// <returns><see langword="false" />, for use as the failing return value at the detection site.</returns>
    /// <remarks>
    /// Every caller first establishes that the block is not final, which is what lets <see cref="Read" /> skip the
    /// snapshot for a final block.
    /// </remarks>
    private bool NeedMoreData()
    {
        Debug.Assert(!_isFinalBlock, "A final block never ends mid-token.");

        _needMoreData = true;
        return false;
    }

    /// <summary>
    /// Returns the byte at <paramref name="offset" /> from the cursor, or <c>0</c> past the end.
    /// </summary>
    /// <param name="offset">The look-ahead offset.</param>
    /// <returns>The byte, or <c>0</c>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly byte Peek(int offset) =>
        _pos + offset < _source.Length ? _source[_pos + offset] : (byte)0;

    /// <summary>
    /// Indicates whether the cursor sits on a carriage return at the end of a non-final buffer, where the next block
    /// may complete a CRLF newline.
    /// </summary>
    /// <returns><see langword="true" /> when the byte's meaning cannot be decided without more data.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly bool PendingCarriageReturn() =>
        !_isFinalBlock && !Eof && Current == (byte)'\r' && _pos + 1 >= _source.Length;

    /// <summary>
    /// Pushes an array or inline-table context onto the container stack, enforcing the maximum bracket nesting depth.
    /// </summary>
    /// <param name="isInlineTable">
    /// <see langword="true" /> for an inline table; <see langword="false" /> for an array.
    /// </param>
    /// <exception cref="TomlFormatException">Thrown when the nesting depth exceeds the configured maximum.</exception>
    private void PushContainer(bool isInlineTable)
    {
        if (_containerCount >= _maxDepth)
            throw Error(string.Format(System.Globalization.CultureInfo.CurrentCulture, TomlResourceStrings.Format_Invalid_TomlNestingTooDeep, _maxDepth));

        // The depth bound is at most 64, so the container being pushed has a bit of the stack to itself.
        ulong bit = 1UL << _containerCount;
        _containers = isInlineTable ? _containers | bit : _containers & ~bit;
        _containerCount++;
    }

    /// <summary>
    /// Runs the scan-state machine until a token is emitted, the input ends, or more data is required.
    /// </summary>
    /// <returns><see langword="true" /> when a token was read.</returns>
    /// <remarks>
    /// The states that run for every line and every value - an expression, a key path, a header path, an array body,
    /// the separators after a value, and a line end - read the source and the cursor into locals and store the cursor
    /// before anything that reads it again, so that the byte at the cursor is loaded once per decision; the rarer
    /// states use the cursor's helpers.
    /// </remarks>
    private bool ReadCore()
    {
        if (_atStart)
        {
            if (!TrySkipByteOrderMark())
                return false;
            _atStart = false;
        }

        while (true)
        {
            switch (_state)
            {
                case TomlScanState.Expression:
                {
                    ReadOnlySpan<byte> source = _source;
                    int pos = SkipBlanks(source, _pos);
                    _pos = pos;
                    if ((uint)pos >= (uint)source.Length)
                    {
                        if (_isFinalBlock)
                            _tokenType = TomlTokenType.None;
                        return false;
                    }

                    // The byte at the cursor decides the branch, in the order of the checks it stands for: a comment, a
                    // carriage return that may yet begin a CRLF, a newline, a header, and otherwise a key.
                    switch (source[pos])
                    {
                        case (byte)'#':
                            return TryScanComment();

                        case (byte)'\n':
                            EndLine(pos + 1);
                            continue;

                        case (byte)'\r':
                            if (pos + 1 >= source.Length)
                            {
                                if (!_isFinalBlock)
                                    return NeedMoreData();
                            }
                            else if (source[pos + 1] == (byte)'\n')
                            {
                                EndLine(pos + 2);
                                continue;
                            }

                            break;

                        case (byte)'[':
                            return TryStartHeader();
                    }

                    _state = TomlScanState.KeyPath;
                    goto case TomlScanState.KeyPath;
                }

                case TomlScanState.HeaderPath:
                {
                    ReadOnlySpan<byte> source = _source;
                    int pos = _pos;
                    if (!TryScanKeySegment(source, ref pos))
                        return false;

                    pos = SkipBlanks(source, pos);
                    _pos = pos;
                    if ((uint)pos >= (uint)source.Length)
                    {
                        if (!_isFinalBlock)
                            return NeedMoreData();
                        throw Error(TomlResourceStrings.Format_Invalid_TomlUnterminatedTable);
                    }

                    byte next = source[pos];
                    if (next == (byte)'.')
                    {
                        _pos = pos + 1;
                        _isFinalKeySegment = false;
                        return true;
                    }

                    if (next != (byte)']')
                        throw Error(TomlResourceStrings.Format_Invalid_TomlUnterminatedTable);

                    pos++;
                    _pos = pos;
                    if (_headerIsArray)
                    {
                        if ((uint)pos >= (uint)source.Length)
                        {
                            if (!_isFinalBlock)
                                return NeedMoreData();
                            throw Error(TomlResourceStrings.Format_Invalid_TomlUnterminatedTable);
                        }

                        if (source[pos] != (byte)']')
                            throw Error(TomlResourceStrings.Format_Invalid_TomlUnterminatedTable);

                        _pos = pos + 1;
                    }

                    _isFinalKeySegment = true;
                    _state = TomlScanState.LineEnd;
                    return true;
                }

                case TomlScanState.KeyPath:
                {
                    ReadOnlySpan<byte> source = _source;
                    int pos = _pos;
                    if (!TryScanKeySegment(source, ref pos))
                        return false;

                    pos = SkipBlanks(source, pos);
                    _pos = pos;
                    if ((uint)pos < (uint)source.Length)
                    {
                        byte next = source[pos];
                        if (next == (byte)'.')
                        {
                            _pos = pos + 1;
                            _isFinalKeySegment = false;
                            return true;
                        }

                        if (next == (byte)'=')
                        {
                            _pos = pos + 1;
                            _isFinalKeySegment = true;
                            _state = TomlScanState.Value;
                            return true;
                        }
                    }
                    else if (!_isFinalBlock)
                    {
                        return NeedMoreData();
                    }

                    throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedEquals);
                }

                case TomlScanState.Value:
                {
                    SkipInlineWhitespace();
                    return TryScanValue();
                }

                case TomlScanState.ArrayBody:
                {
                    ReadOnlySpan<byte> source = _source;
                    int pos = SkipBlanks(source, _pos);
                    _pos = pos;
                    if ((uint)pos >= (uint)source.Length)
                    {
                        if (!_isFinalBlock)
                            return NeedMoreData();
                        throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidArray);
                    }

                    switch (source[pos])
                    {
                        case (byte)'#':
                            return TryScanComment();

                        case (byte)'\n':
                            EndLine(pos + 1);
                            continue;

                        case (byte)'\r':
                            if (pos + 1 >= source.Length)
                            {
                                if (!_isFinalBlock)
                                    return NeedMoreData();
                            }
                            else if (source[pos + 1] == (byte)'\n')
                            {
                                EndLine(pos + 2);
                                continue;
                            }

                            break;

                        case (byte)']':
                            CloseContainer(TomlTokenType.EndArray);
                            return true;
                    }

                    return TryScanValue();
                }

                case TomlScanState.InlineBody:
                {
                    SkipInlineWhitespace();
                    if (_specVersion == TomlSpecVersion.V1_1)
                    {
                        if (!Eof && Current == (byte)'#')
                            return TryScanComment();

                        if (PendingCarriageReturn())
                            return NeedMoreData();

                        if (AtNewline())
                        {
                            ConsumeNewline();
                            continue;
                        }
                    }

                    if (Eof && !_isFinalBlock)
                        return NeedMoreData();

                    if (!Eof && Current == (byte)'}')
                    {
                        if (_inlineAfterComma && _specVersion != TomlSpecVersion.V1_1)
                            throw Error(TomlResourceStrings.Format_Invalid_TomlInlineTableTrailingComma);

                        CloseContainer(TomlTokenType.EndInlineTable);
                        return true;
                    }

                    _state = TomlScanState.KeyPath;
                    continue;
                }

                case TomlScanState.AfterValue:
                {
                    if (_containerCount == 0)
                    {
                        _state = TomlScanState.LineEnd;
                        goto case TomlScanState.LineEnd;
                    }

                    ReadOnlySpan<byte> source = _source;
                    int pos = SkipBlanks(source, _pos);
                    _pos = pos;
                    if ((_containers & (1UL << (_containerCount - 1))) == 0)
                    {
                        // Inside an array: the ws-comment-newline production separates elements.
                        if ((uint)pos >= (uint)source.Length)
                        {
                            if (!_isFinalBlock)
                                return NeedMoreData();
                            throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidArray);
                        }

                        switch (source[pos])
                        {
                            case (byte)'#':
                                return TryScanComment();

                            case (byte)'\n':
                                EndLine(pos + 1);
                                continue;

                            case (byte)'\r':
                                if (pos + 1 >= source.Length)
                                {
                                    if (!_isFinalBlock)
                                        return NeedMoreData();
                                }
                                else if (source[pos + 1] == (byte)'\n')
                                {
                                    EndLine(pos + 2);
                                    continue;
                                }

                                break;

                            case (byte)',':
                                _pos = pos + 1;
                                _state = TomlScanState.ArrayBody;
                                continue;

                            case (byte)']':
                                CloseContainer(TomlTokenType.EndArray);
                                return true;
                        }

                        throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidArray);
                    }

                    // Inside an inline table: TOML v1.1.0 permits the full separator production; v1.0 only ws.
                    if (_specVersion == TomlSpecVersion.V1_1)
                    {
                        if (!Eof && Current == (byte)'#')
                            return TryScanComment();

                        if (PendingCarriageReturn())
                            return NeedMoreData();

                        if (AtNewline())
                        {
                            ConsumeNewline();
                            continue;
                        }
                    }

                    if (Eof)
                    {
                        if (!_isFinalBlock)
                            return NeedMoreData();
                        throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidInlineTable);
                    }

                    if (Current == (byte)',')
                    {
                        Advance();
                        _inlineAfterComma = true;
                        _state = TomlScanState.InlineBody;
                        continue;
                    }

                    if (Current == (byte)'}')
                    {
                        CloseContainer(TomlTokenType.EndInlineTable);
                        return true;
                    }

                    throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidInlineTable);
                }

                case TomlScanState.LineEnd:
                default:
                {
                    ReadOnlySpan<byte> source = _source;
                    int pos = SkipBlanks(source, _pos);
                    _pos = pos;
                    if ((uint)pos >= (uint)source.Length)
                    {
                        if (!_isFinalBlock)
                        {
                            // The expression is complete; pause in LineEnd so a continuation block may not start a
                            // new expression on the same line.
                            return false;
                        }

                        _state = TomlScanState.Expression;
                        continue;
                    }

                    byte next = source[pos];
                    if (next == (byte)'\n')
                    {
                        EndLine(pos + 1);
                    }
                    else if (next == (byte)'#')
                    {
                        return TryScanComment();
                    }
                    else
                    {
                        // Only a CRLF ends the line; a carriage return at the end of a block that is not final may yet
                        // be one.
                        if (next != (byte)'\r')
                            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedNewline);

                        if (pos + 1 >= source.Length)
                        {
                            if (!_isFinalBlock)
                                return NeedMoreData();
                            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedNewline);
                        }

                        if (source[pos + 1] != (byte)'\n')
                            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedNewline);

                        EndLine(pos + 2);
                    }

                    _state = TomlScanState.Expression;
                    goto case TomlScanState.Expression;
                }
            }
        }
    }

    /// <summary>
    /// Records the raw content range of the current token.
    /// </summary>
    /// <param name="start">The byte offset at which the content begins.</param>
    /// <param name="length">The content length in bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SetValueSpan(int start, int length)
    {
        _valueStart = start;
        _valueLength = length;
    }

    /// <summary>
    /// Skips spaces and tabs at the cursor.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SkipInlineWhitespace() =>
        _pos = SkipBlanks(_source, _pos);

    /// <summary>
    /// Advances the cursor past the run of bytes drawn from <paramref name="plainBytes" /> that begins at it, testing
    /// the first bytes one at a time against the masks of the same bytes.
    /// </summary>
    /// <param name="low">The mask of the bytes below 64 the run may hold, bit <c>b</c> set for a byte <c>b</c>.</param>
    /// <param name="high">
    /// The mask of the bytes from 64 to 127 the run may hold, bit <c>b - 64</c> set for a byte <c>b</c>.
    /// </param>
    /// <param name="plainBytes">
    /// The bytes the run may hold, which the masks describe, none of them a line ending.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SkipPlainRun(ulong low, ulong high, SearchValues<byte> plainBytes) =>
        _pos = SkipPlainRun(_source, _pos, low, high, plainBytes);

    /// <summary>
    /// Returns the end of the run of bytes drawn from <paramref name="plainBytes" /> that begins at
    /// <paramref name="pos" />, testing the first bytes one at a time against the masks of the same bytes.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="pos">The offset at which the run begins.</param>
    /// <param name="low">The mask of the bytes below 64 the run may hold, bit <c>b</c> set for a byte <c>b</c>.</param>
    /// <param name="high">
    /// The mask of the bytes from 64 to 127 the run may hold, bit <c>b - 64</c> set for a byte <c>b</c>.
    /// </param>
    /// <param name="plainBytes">
    /// The bytes the run may hold, which the masks describe, none of them a line ending.
    /// </param>
    /// <returns>
    /// The offset of the first byte after the run, or the source's length when the run reaches its end.
    /// </returns>
    /// <remarks>
    /// A key or string is usually short, so testing its bytes one at a time costs less than starting a vectorized
    /// search; a run still going after <see cref="ScalarRunLength" /> bytes is finished by the vectorized search.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SkipPlainRun(ReadOnlySpan<byte> source, int pos, ulong low, ulong high, SearchValues<byte> plainBytes)
    {
        int limit = source.Length - pos > ScalarRunLength ? pos + ScalarRunLength : source.Length;
        while (pos < limit && IsInByteMasks(source[pos], low, high))
            pos++;

        return pos == limit && pos < source.Length ? SkipPlainBytes(source, pos, plainBytes) : pos;
    }

    /// <summary>
    /// Returns the end of the run of bytes drawn from <paramref name="plainBytes" /> that begins at
    /// <paramref name="pos" />.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="pos">The offset at which the run begins.</param>
    /// <param name="plainBytes">The bytes the run may hold, none of them a line ending.</param>
    /// <returns>
    /// The offset of the first byte after the run, or the source's length when the run reaches its end.
    /// </returns>
    private static int SkipPlainBytes(ReadOnlySpan<byte> source, int pos, SearchValues<byte> plainBytes)
    {
        int run = source[pos..].IndexOfAnyExcept(plainBytes);
        return run < 0 ? source.Length : pos + run;
    }

    /// <summary>
    /// Advances the cursor past the run of bytes drawn from <paramref name="plainBytes" /> that begins at it.
    /// </summary>
    /// <param name="plainBytes">The bytes the run may hold, none of them a line ending.</param>
    private void SkipPlainBytes(SearchValues<byte> plainBytes) =>
        _pos = SkipPlainBytes(_source, _pos, plainBytes);

    /// <summary>
    /// Validates and consumes one multi-byte UTF-8 sequence at the cursor.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the sequence was consumed; <see langword="false" /> when the buffer ends inside a
    /// possibly valid sequence and more data is required.
    /// </returns>
    /// <exception cref="TomlFormatException">Thrown when the bytes are not a valid UTF-8 sequence.</exception>
    private bool TryConsumeUtf8Sequence()
    {
        OperationStatus status = Rune.DecodeFromUtf8(_source[_pos..], out _, out int consumed);
        if (status == OperationStatus.Done)
        {
            _pos += consumed;
            return true;
        }

        if (status == OperationStatus.NeedMoreData && !_isFinalBlock)
            return NeedMoreData();

        throw Error(TomlResourceStrings.Format_Invalid_TomlInvalidUtf8);
    }

    /// <summary>
    /// Scans a comment from the <c>#</c> to the end of the line, emitting a <see cref="TomlTokenType.Comment" /> token
    /// and rejecting disallowed control characters.
    /// </summary>
    /// <remarks>
    /// Both TOML v1.0.0 and v1.1.0 prohibit control characters other than tab (U+0000-U+0008, U+000A-U+001F, U+007F)
    /// inside a comment, so the rule is applied unconditionally.
    /// </remarks>
    /// <returns>
    /// <see langword="true" /> when the comment was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryScanComment()
    {
        BeginToken();
        Advance();

        int start = _pos;
        while (true)
        {
            // A run of bytes that need no check beyond their own value is passed over at once, so the checks below see
            // only the bytes that end a run.
            SkipPlainRun(PlainCommentBytesLow, PlainCommentBytesHigh, s_plainCommentBytes);

            if (Eof)
            {
                if (!_isFinalBlock)
                    return NeedMoreData();
                break;
            }

            if (PendingCarriageReturn())
                return NeedMoreData();

            if (AtNewline())
                break;

            byte b = Current;
            if (b == (byte)'\r')
                throw Error(TomlResourceStrings.Format_Invalid_TomlControlCharacter);
            if (b == 0x7F || (b < 0x20 && b != 0x09))
                throw Error(TomlResourceStrings.Format_Invalid_TomlControlCharacter);

            if (b < 0x80)
            {
                Advance();
            }
            else if (!TryConsumeUtf8Sequence())
            {
                return false;
            }
        }

        SetValueSpan(start, _pos - start);
        _textKind = TomlScalarTextKind.Verbatim;
        _tokenType = TomlTokenType.Comment;
        return true;
    }

    /// <summary>
    /// Skips the blanks at a cursor held in a local and scans the key segment after them, a bare key that ends before
    /// the end of the buffer in place and any other key through <see cref="TryScanKeySegment()" />, emitting a
    /// <see cref="TomlTokenType.Key" /> token.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="pos">
    /// The cursor, which the reader's own need not hold; on return, the offset of the byte after the key.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the key was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    /// <remarks>
    /// The commonest key, a bare key, is read without a call: its bytes are the ones <see cref="TryScanKeySegment()" />
    /// reads and its token is the one that method emits. A bare key that reaches the end of the buffer, a quoted key,
    /// and the absence of a key are left to that method, which decides whether more data is needed or the source is in
    /// error.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryScanKeySegment(ReadOnlySpan<byte> source, ref int pos)
    {
        int start = SkipBlanks(source, pos);
        int end = SkipShortBareKey(source, start);
        if (end > start && end < source.Length)
        {
            BeginToken(start);
            SetValueSpan(start, end - start);
            _textKind = TomlScalarTextKind.Verbatim;
            _tokenType = TomlTokenType.Key;
            pos = end;
            return true;
        }

        _pos = start;
        if (!TryScanKeySegment())
            return false;

        pos = _pos;
        return true;
    }

    /// <summary>
    /// Scans a single bare, basic-quoted, or literal-quoted key segment, emitting a <see cref="TomlTokenType.Key" />
    /// token.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the key was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryScanKeySegment()
    {
        ReadOnlySpan<byte> source = _source;
        int start = _pos;
        if ((uint)start >= (uint)source.Length)
        {
            if (!_isFinalBlock)
                return NeedMoreData();
            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedKey);
        }

        BeginToken(start);
        byte b = source[start];
        if (b == (byte)'"' || b == (byte)'\'')
            return TryScanQuotedKeySegment(b);

        int end = SkipBareKey(source, start);
        _pos = end;
        if (end >= source.Length && !_isFinalBlock)
            return NeedMoreData();

        if (end == start)
            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedKey);

        SetValueSpan(start, end - start);
        _textKind = TomlScalarTextKind.Verbatim;
        _tokenType = TomlTokenType.Key;
        return true;
    }

    /// <summary>
    /// Scans a basic-quoted or literal-quoted key segment, whose opening quote is at the cursor, emitting a
    /// <see cref="TomlTokenType.Key" /> token.
    /// </summary>
    /// <param name="quote">The opening quote: the quotation mark or the apostrophe.</param>
    /// <returns>
    /// <see langword="true" /> when the key was scanned; <see langword="false" /> when more data is required.
    /// </returns>
    /// <exception cref="TomlFormatException">
    /// Thrown when the quote opens a multi-line string, which a key may not be.
    /// </exception>
    private bool TryScanQuotedKeySegment(byte quote)
    {
        if (!_isFinalBlock && Peek(1) == quote && _pos + 2 >= _source.Length)
            return NeedMoreData();
        if (Peek(1) == quote && Peek(2) == quote)
            throw Error(TomlResourceStrings.Format_Invalid_TomlMultilineKey);
        if (!(quote == (byte)'"' ? TryScanBasicString() : TryScanLiteralString()))
            return false;
        _tokenType = TomlTokenType.Key;
        return true;
    }

    /// <summary>
    /// Scans a value of any TOML type at the cursor, emitting its first token and updating the lexical state.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when a token was emitted; <see langword="false" /> when more data is required.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryScanValue()
    {
        ReadOnlySpan<byte> source = _source;
        int pos = _pos;
        if ((uint)pos >= (uint)source.Length)
        {
            if (!_isFinalBlock)
                return NeedMoreData();
            throw Error(TomlResourceStrings.Format_Invalid_TomlExpectedValue);
        }

        BeginToken(pos);
        switch (source[pos])
        {
            case (byte)'"':
                // Two quotes at the end of a non-final buffer are ambiguous between an empty string and the opening
                // of a multi-line delimiter.
                if (!_isFinalBlock && Peek(1) == (byte)'"' && _pos + 2 >= _source.Length)
                    return NeedMoreData();

                if (Peek(1) == (byte)'"' && Peek(2) == (byte)'"')
                {
                    if (!TryScanMultilineBasicString())
                        return false;
                }
                else if (!TryScanBasicString())
                {
                    return false;
                }

                _tokenType = TomlTokenType.String;
                _state = TomlScanState.AfterValue;
                return true;

            case (byte)'\'':
                if (!_isFinalBlock && Peek(1) == (byte)'\'' && _pos + 2 >= _source.Length)
                    return NeedMoreData();

                if (Peek(1) == (byte)'\'' && Peek(2) == (byte)'\'')
                {
                    if (!TryScanMultilineLiteralString())
                        return false;
                }
                else if (!TryScanLiteralString())
                {
                    return false;
                }

                _tokenType = TomlTokenType.String;
                _state = TomlScanState.AfterValue;
                return true;

            case (byte)'[':
                Advance();
                PushContainer(isInlineTable: false);
                _tokenType = TomlTokenType.StartArray;
                SetValueSpan(_tokenStart, 0);
                _state = TomlScanState.ArrayBody;
                return true;

            case (byte)'{':
                Advance();
                PushContainer(isInlineTable: true);
                _inlineAfterComma = false;
                _tokenType = TomlTokenType.StartInlineTable;
                SetValueSpan(_tokenStart, 0);
                _state = TomlScanState.InlineBody;
                return true;

            case (byte)'t':
            case (byte)'f':
                if (!TryScanBoolean())
                    return false;
                _state = TomlScanState.AfterValue;
                return true;

            default:
                if (!TryScanNumberOrDateTime())
                    return false;
                _state = TomlScanState.AfterValue;
                return true;
        }
    }

    /// <summary>
    /// Skips a leading UTF-8 byte-order mark at the document start.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when scanning may proceed; <see langword="false" /> when the buffer ends inside a
    /// possible byte-order mark and more data is required.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TrySkipByteOrderMark()
    {
        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        if (_source.Length >= 3)
        {
            if (_source.StartsWith(bom))
            {
                _pos = 3;
                _lineStart = 3;
            }

            return true;
        }

        if (!_isFinalBlock && bom[.._source.Length].SequenceEqual(_source))
            return NeedMoreData();

        return true;
    }

    /// <summary>
    /// Begins a header at the opening bracket, emitting a <see cref="TomlTokenType.TableHeader" /> or
    /// <see cref="TomlTokenType.ArrayTableHeader" /> token and switching to header-path context.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the header token was emitted; <see langword="false" /> when more data is required
    /// to distinguish a table header from an array-of-tables header.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryStartHeader()
    {
        BeginToken();
        Advance();

        if (Eof && !_isFinalBlock)
            return NeedMoreData();

        _headerIsArray = !Eof && Current == (byte)'[';
        if (_headerIsArray)
            Advance();

        _tokenType = _headerIsArray ? TomlTokenType.ArrayTableHeader : TomlTokenType.TableHeader;
        SetValueSpan(_tokenStart, 0);
        _state = TomlScanState.HeaderPath;
        return true;
    }
}
