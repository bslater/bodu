// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.Lex.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Low-level lexing helpers and row-store factories for the YAML parser: byte cursor management, indentation and
/// line-break tracking, whitespace and comment skipping, document-boundary detection, and node construction.
/// </summary>
internal sealed partial class YamlParser
{
    /// <summary>The bytes that are a whole YAML-printable character by themselves: tab, line feed, carriage return, and the printable ASCII range.</summary>
    private static readonly SearchValues<byte> s_plainSourceBytes = SearchValues.Create(CreatePlainSourceBytes());

    /// <summary>The bytes at which a block line's plain scalar or simple key may stop: the end-of-input sentinel, a line break, a colon, and a number sign.</summary>
    private static readonly SearchValues<byte> s_plainLineStops = SearchValues.Create("\0\n\r:#"u8);

    /// <summary>The bytes that end an anchor or alias name or a shorthand tag: a space, a tab, a line break, and the flow indicators.</summary>
    private static readonly SearchValues<byte> s_nameStops = SearchValues.Create(" \t\n\r,[]{}"u8);

    /// <summary>The bytes at which the search for a verbatim tag's closing angle bracket stops: a space, a tab, a line break, and the bracket.</summary>
    private static readonly SearchValues<byte> s_verbatimTagStops = SearchValues.Create(" \t\n\r>"u8);

    /// <summary>The bytes at which a probe of a double-quoted scalar on its line stops: the quote, a backslash, and a line break.</summary>
    private static readonly SearchValues<byte> s_doubleQuotedLineStops = SearchValues.Create("\"\\\n\r"u8);

    /// <summary>
    /// Gets a value indicating whether the cursor has reached the end of the source.
    /// </summary>
    /// <value><see langword="true" /> when no more bytes remain; otherwise <see langword="false" />.</value>
    private bool AtEnd => _pos >= _length;

    /// <summary>
    /// Returns the byte at the cursor, or zero at end of input.
    /// </summary>
    /// <returns>The current byte, or zero.</returns>
    private byte Peek() => _pos < _length ? _source[_pos] : (byte)0;

    /// <summary>
    /// Returns the byte at the given offset from the cursor, or zero when out of range.
    /// </summary>
    /// <param name="offset">The offset from the current position.</param>
    /// <returns>The byte at the offset, or zero.</returns>
    private byte PeekAt(int offset)
    {
        int i = _pos + offset;
        return i < _length ? _source[i] : (byte)0;
    }

    /// <summary>
    /// Gets the zero-based byte column of the cursor within the current line.
    /// </summary>
    /// <returns>The column index.</returns>
    private int CurrentColumn() => _pos - _lineStart;

    /// <summary>
    /// Advances the cursor by one byte, collapsing a CR/LF or CRLF line break and updating line tracking.
    /// </summary>
    private void Advance()
    {
        if (_pos >= _length)
            return;

        byte b = _source[_pos];
        if (b == (byte)'\n')
        {
            _pos++;
            _line++;
            _lineStart = _pos;
        }
        else if (b == (byte)'\r')
        {
            _pos++;
            if (_pos < _length && _source[_pos] == (byte)'\n')
                _pos++;

            _line++;
            _lineStart = _pos;
        }
        else
        {
            _pos++;
        }
    }

    /// <summary>
    /// Determines whether a byte is a line break or the end-of-input sentinel.
    /// </summary>
    /// <param name="b">The byte to test.</param>
    /// <returns><see langword="true" /> when the byte ends the current line.</returns>
    private static bool IsBreakOrEnd(byte b) => b is 0 or (byte)'\n' or (byte)'\r';

    /// <summary>
    /// Determines whether a byte is a space, a line break, or the end-of-input sentinel.
    /// </summary>
    /// <param name="b">The byte to test.</param>
    /// <returns><see langword="true" /> when the byte separates or terminates a token.</returns>
    private static bool IsBlankOrBreakOrEnd(byte b) => b is (byte)' ' or (byte)'\t' || IsBreakOrEnd(b);

    /// <summary>
    /// Advances over inline spaces and tabs without crossing a line break.
    /// </summary>
    private void SkipSpaces()
    {
        ReadOnlySpan<byte> source = _source.AsSpan(0, _length);
        int pos = _pos;
        while ((uint)pos < (uint)source.Length && source[pos] is (byte)' ' or (byte)'\t')
            pos++;

        _pos = pos;
    }

    /// <summary>
    /// Finds the line break that ends the line at or after a byte offset.
    /// </summary>
    /// <param name="offset">The byte offset at which the search begins.</param>
    /// <returns>The byte offset of the line break, or the source length when the line runs to the end.</returns>
    /// <remarks>
    /// The source holds no NUL byte, which the validation rejects, so the line ends exactly where a scan that stops at
    /// a line break or at the end-of-input sentinel stops.
    /// </remarks>
    private int FindLineBreak(int offset)
    {
        int lineBreak = _source.AsSpan(offset, _length - offset).IndexOfAny((byte)'\n', (byte)'\r');
        return lineBreak < 0 ? _length : offset + lineBreak;
    }

    /// <summary>
    /// Consumes trailing spaces and an optional comment on the current line, then the line break.
    /// </summary>
    private void SkipLineTrailing()
    {
        SkipSpaces();
        if (Peek() == (byte)'#')
        {
            RequireCommentSpacing();
            _pos = FindLineBreak(_pos);
        }
        else if (!IsBreakOrEnd(Peek()))
        {
            throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);
        }

        if (!AtEnd)
            Advance();
    }

    /// <summary>
    /// Verifies that a comment indicator at the cursor is preceded by whitespace or begins the line.
    /// </summary>
    /// <exception cref="YamlFormatException">The comment is glued to preceding content.</exception>
    private void RequireCommentSpacing()
    {
        if (_pos > _lineStart && _source[_pos - 1] is not ((byte)' ' or (byte)'\t'))
            throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlCommentSpacing);
    }

    /// <summary>
    /// Advances past blank lines and comment-only lines, leaving the cursor at the first non-space content byte.
    /// </summary>
    /// <remarks>
    /// The leading whitespace of a structural content line is its indentation, which YAML requires to be spaces only. A
    /// tab encountered before content is therefore rejected; tabs on blank or comment-only lines are immaterial and
    /// pass through.
    /// </remarks>
    /// <exception cref="YamlFormatException">A tab is used to indent a structural content line.</exception>
    private void SkipBlankCommentLines()
    {
        ReadOnlySpan<byte> source = _source.AsSpan(0, _length);
        int pos = _pos;
        while ((uint)pos < (uint)source.Length)
        {
            // Leading whitespace is almost always spaces alone, so they are passed over first; a tab among them is
            // recorded where the first one appears.
            int tabOffset = -1;
            while ((uint)pos < (uint)source.Length && source[pos] == (byte)' ')
                pos++;

            if ((uint)pos < (uint)source.Length && source[pos] == (byte)'\t')
            {
                tabOffset = pos;
                while ((uint)pos < (uint)source.Length && source[pos] is (byte)' ' or (byte)'\t')
                    pos++;
            }

            if ((uint)pos >= (uint)source.Length)
                break;

            byte c = source[pos];
            if (c == (byte)'#')
            {
                // A comment runs to the line break or the end of the input, so it is passed over in one search.
                int lineBreak = source[pos..].IndexOfAny((byte)'\n', (byte)'\r');
                if (lineBreak < 0)
                {
                    pos = source.Length;
                    break;
                }

                pos += lineBreak;
                c = source[pos];
            }

            if (c is (byte)'\n' or (byte)'\r')
            {
                // A carriage return and line feed are one line break, as Advance reads them.
                pos += c == (byte)'\r' && (uint)(pos + 1) < (uint)source.Length && source[pos + 1] == (byte)'\n' ? 2 : 1;
                _line++;
                _lineStart = pos;
                continue;
            }

            // Structural content begins here, so the leading whitespace is indentation and must not contain a tab.
            _pos = pos;
            if (tabOffset >= 0)
                throw ErrorAt(tabOffset, YamlResourceStrings.Format_Invalid_YamlTabIndentation);

            return;
        }

        _pos = pos;
    }

    /// <summary>
    /// Validates that the source is well-formed UTF-8 containing only YAML-printable characters, rejecting invalid byte
    /// sequences and non-printable control characters before structural parsing begins.
    /// </summary>
    /// <exception cref="YamlFormatException">
    /// The source contains invalid UTF-8 or a non-printable control character.
    /// </exception>
    /// <remarks>
    /// Printable ASCII, tab, line feed, and carriage return are each a whole character that needs no decoding, so the
    /// scan passes over every run of them in one vectorized search and decodes only the characters between the runs.
    /// The first character that is not valid UTF-8 or not printable is reported at its offset, as a
    /// character-by-character decode would report it.
    /// </remarks>
    private void ValidateSource()
    {
        ReadOnlySpan<byte> span = _source.AsSpan(0, _length);
        int offset = 0;
        while (true)
        {
            int run = span[offset..].IndexOfAnyExcept(s_plainSourceBytes);
            if (run < 0)
                return;

            offset += run;
            do
            {
                OperationStatus status = Rune.DecodeFromUtf8(span[offset..], out Rune rune, out int consumed);
                if (status != OperationStatus.Done)
                    throw ErrorAt(offset, YamlResourceStrings.Format_Invalid_YamlInvalidUtf8);

                if (!IsYamlPrintable(rune))
                    throw ErrorAt(offset, YamlResourceStrings.Format_Invalid_YamlControlCharacter);

                offset += consumed;
            }
            while (offset < span.Length && span[offset] >= 0x80);
        }
    }

    /// <summary>
    /// Lists the bytes that are a whole YAML-printable character by themselves.
    /// </summary>
    /// <returns>Tab, line feed, carriage return, and the bytes from space to tilde.</returns>
    private static byte[] CreatePlainSourceBytes()
    {
        var bytes = new byte[3 + (0x7E - 0x20 + 1)];
        bytes[0] = 0x09;
        bytes[1] = 0x0A;
        bytes[2] = 0x0D;
        for (int b = 0x20; b <= 0x7E; b++)
            bytes[3 + b - 0x20] = (byte)b;

        return bytes;
    }

    /// <summary>
    /// Determines whether a Unicode scalar value is permitted to appear literally in YAML source.
    /// </summary>
    /// <param name="rune">The decoded Unicode scalar value.</param>
    /// <returns><see langword="true" /> when the character is a YAML-printable character.</returns>
    /// <remarks>
    /// Implements the YAML 1.2 <c>c-printable</c> production. Surrogate code points cannot occur because a
    /// <see cref="Rune" /> only holds valid scalar values, so they are excluded implicitly.
    /// </remarks>
    private static bool IsYamlPrintable(Rune rune)
    {
        int v = rune.Value;
        return v is 0x09 or 0x0A or 0x0D or 0x85
            || (v >= 0x20 && v <= 0x7E)
            || (v >= 0xA0 && v <= 0xD7FF)
            || (v >= 0xE000 && v <= 0xFFFD)
            || (v >= 0x10000 && v <= 0x10FFFF);
    }

    /// <summary>
    /// Creates a format exception anchored at a specific byte offset, computing its line and column.
    /// </summary>
    /// <param name="offset">The zero-based byte offset of the error.</param>
    /// <param name="message">The error message.</param>
    /// <returns>The exception to throw.</returns>
    private YamlFormatException ErrorAt(int offset, string message)
    {
        (int line, int column) = GetLineAndColumn(_source, _length, offset);
        return new YamlFormatException(message, line, column, offset);
    }

    /// <summary>
    /// Computes the 1-based line and column of a byte offset in a source, counting a line feed, a carriage return and
    /// line feed pair, or a lone carriage return as one line break.
    /// </summary>
    /// <param name="source">The UTF-8 source.</param>
    /// <param name="length">The number of bytes of <paramref name="source" /> that hold the source.</param>
    /// <param name="offset">The zero-based byte offset.</param>
    /// <returns>The 1-based line, and the 1-based column counted in UTF-8 bytes from the start of the line.</returns>
    internal static (int Line, int Column) GetLineAndColumn(byte[] source, int length, int offset)
    {
        int line = 0;
        int lineStart = 0;
        int limit = Math.Min(offset, length);
        for (int i = 0; i < limit; i++)
        {
            byte b = source[i];
            if (b == (byte)'\n')
            {
                line++;
                lineStart = i + 1;
            }
            else if (b == (byte)'\r' && (i + 1 >= length || source[i + 1] != (byte)'\n'))
            {
                // A lone CR is a line break (Advance collapses CRLF, so only count the CR when no LF follows).
                line++;
                lineStart = i + 1;
            }
        }

        return (line + 1, offset - lineStart + 1);
    }

    /// <summary>
    /// Determines whether the cursor is at the end of the stream.
    /// </summary>
    /// <returns><see langword="true" /> when no content remains.</returns>
    private bool AtStreamEnd() => AtEnd;

    /// <summary>
    /// Determines whether the cursor is at a document-boundary marker (<c>---</c> or <c>...</c>) at column zero, or at
    /// a byte-order mark at column zero that opens the prefix of a following document.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when a document marker, or the prefix of the next document, begins at the cursor.
    /// </returns>
    private bool AtDocumentBoundary()
    {
        if (CurrentColumn() != 0)
            return false;

        return IsMarkerAt(_pos, (byte)'-') || IsMarkerAt(_pos, (byte)'.') || AtByteOrderMarkBeforeDocumentStart();
    }

    /// <summary>
    /// Determines whether a three-character document marker (<c>---</c> or <c>...</c>) followed by a separator begins
    /// at a byte offset.
    /// </summary>
    /// <param name="offset">The byte offset to test.</param>
    /// <param name="marker">The marker character, <c>-</c> or <c>.</c>.</param>
    /// <returns><see langword="true" /> when the marker begins at <paramref name="offset" />.</returns>
    private bool IsMarkerAt(int offset, byte marker) =>
        ByteAt(offset) == marker && ByteAt(offset + 1) == marker && ByteAt(offset + 2) == marker
        && IsBlankOrBreakOrEnd(ByteAt(offset + 3));

    /// <summary>
    /// Returns the byte at an absolute offset, or zero when the offset is past the end of the source.
    /// </summary>
    /// <param name="offset">The byte offset.</param>
    /// <returns>The byte at the offset, or zero.</returns>
    private byte ByteAt(int offset) => offset < _length ? _source[offset] : (byte)0;

    /// <summary>
    /// Determines whether a UTF-8 byte-order mark begins at a byte offset.
    /// </summary>
    /// <param name="offset">The byte offset to test.</param>
    /// <returns><see langword="true" /> when the three bytes at <paramref name="offset" /> encode U+FEFF.</returns>
    private bool IsByteOrderMarkAt(int offset) =>
        ByteAt(offset) == 0xEF && ByteAt(offset + 1) == 0xBB && ByteAt(offset + 2) == 0xBF;

    /// <summary>
    /// Determines whether a byte-order mark at the cursor opens the prefix of a following document: after it come only
    /// blank lines, comment lines, and further byte-order marks at the start of a line, and then a <c>---</c> marker.
    /// </summary>
    /// <returns><see langword="true" /> when the byte-order mark belongs to the next document.</returns>
    /// <remarks>
    /// A byte-order mark may begin any document in a stream but cannot appear inside one, so a mark at the start of a
    /// line ends the current document when the next document's <c>---</c> follows it.
    /// </remarks>
    private bool AtByteOrderMarkBeforeDocumentStart()
    {
        if (!IsByteOrderMarkAt(_pos))
            return false;

        int p = _pos;
        while (true)
        {
            // Here p is at the start of a line; marks there are part of the prefix, and the marker may follow them.
            while (IsByteOrderMarkAt(p))
                p += 3;

            if (IsMarkerAt(p, (byte)'-'))
                return true;

            while (ByteAt(p) is (byte)' ' or (byte)'\t')
                p++;

            if (ByteAt(p) == (byte)'#')
            {
                while (!IsBreakOrEnd(ByteAt(p)))
                    p++;
            }

            if (p >= _length || ByteAt(p) is not ((byte)'\n' or (byte)'\r'))
                return false;

            p += ByteAt(p) == (byte)'\r' && ByteAt(p + 1) == (byte)'\n' ? 2 : 1;
        }
    }

    /// <summary>
    /// Advances past the prefix that may precede a document: blank lines, comment lines, and a byte-order mark at the
    /// start of any of them, leaving the cursor at the document's first directive, marker, or content byte.
    /// </summary>
    /// <remarks>
    /// A byte-order mark may begin any document in a stream, not only the first, and may also begin the first content
    /// line after a document's <c>---</c>. Columns on the rest of the mark's line count from after the mark, so a
    /// marker or key that follows it is at column zero.
    /// </remarks>
    private void SkipDocumentPrefix()
    {
        while (true)
        {
            SkipBlankCommentLines();
            if (CurrentColumn() != 0 || !IsByteOrderMarkAt(_pos))
                return;

            _pos += 3;
            _lineStart = _pos;
        }
    }

    /// <summary>
    /// Validates and applies the document's <c>%YAML</c>/<c>%TAG</c> directives, then consumes a single leading
    /// <c>---</c> document-start marker.
    /// </summary>
    /// <exception cref="YamlFormatException">A directive is malformed or repeated.</exception>
    private void SkipDirectivesAndDocumentStart()
    {
        _tagHandles = null;
        _documentStartConsumed = false;

        // Each document starts from the requested baseline version; a %YAML directive then overrides it for this
        // document only (the directive is honored over the configured option).
        _version = _optionVersion;
        bool yamlDirectiveSeen = false;
        bool directiveSeen = false;

        while (true)
        {
            SkipBlankCommentLines();
            if (!AtEnd && CurrentColumn() == 0 && Peek() == (byte)'%')
            {
                directiveSeen = true;
                ProcessDirective(ref yamlDirectiveSeen);
                continue;
            }

            break;
        }

        SkipBlankCommentLines();
        if (!AtEnd && CurrentColumn() == 0 && Peek() == (byte)'-' && AtDocumentBoundary())
        {
            Advance();
            Advance();
            Advance();
            _documentStartConsumed = true;

            // A block mapping cannot begin on the document-start line.
            SkipSpaces();
            if (!IsBreakOrEnd(Peek()) && Peek() != (byte)'#' && TryDetectBlockMapping(0))
                throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);
        }
        else if (directiveSeen)
        {
            // A directive must be followed by an explicit '---' document-start marker.
            throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlInvalidDirective);
        }
    }

    /// <summary>
    /// Parses and validates a single directive line beginning at the cursor, applying <c>%TAG</c> handles and checking
    /// <c>%YAML</c> version constraints. Unknown (reserved) directives are ignored per the specification.
    /// </summary>
    /// <param name="yamlDirectiveSeen">
    /// Tracks whether a <c>%YAML</c> directive has already appeared in the current document.
    /// </param>
    /// <exception cref="YamlFormatException">The directive is malformed or repeated.</exception>
    private void ProcessDirective(ref bool yamlDirectiveSeen)
    {
        int lineStart = _pos;
        Advance(); // '%'

        int nameStart = _pos;
        while (!IsBlankOrBreakOrEnd(Peek()))
            _pos++;

        string name = Utf8(nameStart, _pos - nameStart);

        if (name == "YAML")
        {
            if (yamlDirectiveSeen)
                throw ErrorAt(lineStart, YamlResourceStrings.Format_Invalid_YamlInvalidDirective);

            yamlDirectiveSeen = true;
            string version = ReadDirectiveParameter();
            if (version is not ("1.1" or "1.2"))
                throw ErrorAt(lineStart, YamlResourceStrings.Format_Invalid_YamlInvalidDirective);

            // Honor the document's declared version for scalar resolution, overriding the configured option.
            _version = version == "1.1" ? YamlSpecVersion.V1_1 : YamlSpecVersion.V1_2;
        }
        else if (name == "TAG")
        {
            string handle = ReadDirectiveParameter();
            string prefix = ReadDirectiveParameter();
            if (!IsValidTagHandle(handle) || prefix.Length == 0)
                throw ErrorAt(lineStart, YamlResourceStrings.Format_Invalid_YamlInvalidDirective);

            _tagHandles ??= new Dictionary<string, string>(StringComparer.Ordinal);
            if (!_tagHandles.TryAdd(handle, prefix))
                throw ErrorAt(lineStart, YamlResourceStrings.Format_Invalid_YamlInvalidDirective);
        }

        // A known directive permits only a trailing comment after its parameters.
        if (name is "YAML" or "TAG")
        {
            SkipSpaces();
            if (!IsBreakOrEnd(Peek()) && Peek() != (byte)'#')
                throw ErrorAt(lineStart, YamlResourceStrings.Format_Invalid_YamlInvalidDirective);
        }

        // Consume the remainder of the directive line.
        while (!IsBreakOrEnd(Peek()))
            _pos++;

        if (!AtEnd)
            Advance();
    }

    /// <summary>
    /// Reads the next whitespace-delimited parameter token on the current directive line.
    /// </summary>
    /// <returns>The parameter text, or the empty string when none remains on the line.</returns>
    private string ReadDirectiveParameter()
    {
        SkipSpaces();
        int start = _pos;
        while (!IsBlankOrBreakOrEnd(Peek()))
            _pos++;

        return Utf8(start, _pos - start);
    }

    /// <summary>
    /// Determines whether a tag handle is one of the three valid forms: the primary (<c>!</c>), secondary (<c>!!</c>),
    /// or a named handle (<c>!name!</c>) whose name is made of the ASCII letters, digits and hyphens that YAML 1.2
    /// calls <c>ns-word-char</c>.
    /// </summary>
    /// <param name="handle">The handle text.</param>
    /// <returns><see langword="true" /> when the handle is well-formed.</returns>
    private static bool IsValidTagHandle(string handle)
    {
        if (handle is "!" or "!!")
            return true;

        if (handle.Length < 3 || handle[0] != '!' || handle[^1] != '!')
            return false;

        for (int i = 1; i < handle.Length - 1; i++)
        {
            char c = handle[i];
            if (!char.IsAsciiLetterOrDigit(c) && c != '-')
                return false;
        }

        return true;
    }

    /// <summary>
    /// Consumes the mapping value indicator <c>:</c> after a key.
    /// </summary>
    /// <exception cref="YamlFormatException">No value indicator follows the key.</exception>
    private void ExpectValueIndicator()
    {
        SkipSpaces();
        if (Peek() == (byte)':')
        {
            Advance();
            return;
        }

        throw Error(YamlResourceStrings.Format_Invalid_YamlExpectedValue);
    }

    /// <summary>
    /// Finds the first byte at or after <paramref name="offset" /> that can stop a plain scalar or simple key on a
    /// block line: a line break, a colon, or a number sign.
    /// </summary>
    /// <param name="offset">The byte offset at which the search begins.</param>
    /// <returns>The byte offset of that byte, or the source length when no such byte follows.</returns>
    /// <remarks>
    /// Every other byte continues the scalar or key whatever surrounds it, so the scans pass over a run of them at once
    /// and examine only the byte that ends it.
    /// </remarks>
    private int FindPlainLineStop(int offset)
    {
        int stop = _source.AsSpan(offset, _length - offset).IndexOfAny(s_plainLineStops);
        return stop < 0 ? _length : offset + stop;
    }

    /// <summary>
    /// Returns the end of the source range from <paramref name="start" /> to <paramref name="end" /> once its trailing
    /// spaces and tabs are removed.
    /// </summary>
    /// <param name="start">The byte offset at which the range begins.</param>
    /// <param name="end">The byte offset just past the range.</param>
    /// <returns>
    /// The byte offset just past the range's last byte that is not a space or tab, or <paramref name="start" />.
    /// </returns>
    /// <remarks>
    /// A range rarely ends in white space, so its last byte is tested before the range is searched.
    /// </remarks>
    private int TrimmedEnd(int start, int end) =>
        end > start && _source[end - 1] is not ((byte)' ' or (byte)'\t')
            ? end
            : start + 1 + _source.AsSpan(start, end - start).LastIndexOfAnyExcept((byte)' ', (byte)'\t');

    /// <summary>
    /// Probes whether the current line begins a block mapping entry by scanning a candidate simple key followed by a
    /// value indicator, without advancing the cursor.
    /// </summary>
    /// <param name="indent">The candidate mapping indentation (unused by the scan but kept for symmetry).</param>
    /// <returns><see langword="true" /> when the line is a mapping entry; otherwise <see langword="false" />.</returns>
    private bool TryDetectBlockMapping(int indent)
    {
        _ = indent;
        int savePos = _pos;
        int saveLine = _line;
        int saveLineStart = _lineStart;
        try
        {
            return ScanSimpleKeyHasColon();
        }
        finally
        {
            _pos = savePos;
            _line = saveLine;
            _lineStart = saveLineStart;
        }
    }

    /// <summary>
    /// Scans a candidate simple key on the current line and reports whether a value indicator follows it.
    /// </summary>
    /// <returns><see langword="true" /> when a <c>:</c> value indicator terminates the key on this line.</returns>
    private bool ScanSimpleKeyHasColon()
    {
        byte c = Peek();

        // An explicit key indicator '?' introduces a mapping entry even without a colon on the same line.
        if (c == (byte)'?' && IsBlankOrBreakOrEnd(PeekAt(1)))
            return true;

        if (c == (byte)'"' || c == (byte)'\'')
        {
            if (!SkipQuotedOnLine(c))
                return false;

            SkipSpaces();
            return Peek() == (byte)':' && IsBlankOrBreakOrEnd(PeekAt(1));
        }

        int start = _pos;
        while (true)
        {
            _pos = FindPlainLineStop(_pos);
            byte b = Peek();
            if (IsBreakOrEnd(b))
                return false;

            if (b == (byte)':')
            {
                if (IsBlankOrBreakOrEnd(PeekAt(1)))
                    return true;
            }
            else if (_pos > start && _source[_pos - 1] is (byte)' ' or (byte)'\t')
            {
                // A number sign after a space or tab begins a comment, which ends the line's content.
                return false;
            }

            _pos++;
        }
    }

    /// <summary>
    /// Skips a single-line quoted scalar during probing, returning whether it terminated on the line.
    /// </summary>
    /// <param name="quote">The quote byte, either a single or double quote.</param>
    /// <returns><see langword="true" /> when a matching closing quote was found on the line.</returns>
    /// <remarks>
    /// The scalar's content is passed over a run at a time, to the next quote, line break or, in a double-quoted
    /// scalar, backslash. A backslash escapes the byte after it, whatever that byte is, and two single quotes stand for
    /// one, so neither closes the scalar.
    /// </remarks>
    private bool SkipQuotedOnLine(byte quote)
    {
        _pos++; // opening quote
        while (_pos < _length)
        {
            ReadOnlySpan<byte> rest = _source.AsSpan(_pos, _length - _pos);
            int stop = quote == (byte)'"'
                ? rest.IndexOfAny(s_doubleQuotedLineStops)
                : rest.IndexOfAny((byte)'\'', (byte)'\n', (byte)'\r');
            if (stop < 0)
            {
                _pos = _length;
                return false;
            }

            _pos += stop;
            byte b = _source[_pos];
            if (b is (byte)'\n' or (byte)'\r')
                return false;

            if (b == (byte)'\\' || (quote == (byte)'\'' && PeekAt(1) == (byte)'\''))
            {
                _pos += 2;
                continue;
            }

            _pos++;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Reads a simple mapping key (plain or single-line quoted), leaving the cursor at the value indicator.
    /// </summary>
    /// <param name="mergeKey">
    /// When the method returns, whether the key is the plain, untagged scalar <c>&lt;&lt;</c>.
    /// </param>
    /// <returns>
    /// The key's text: a span of the source, or of the decoded text for a quoted key that needed decoding.
    /// </returns>
    /// <remarks>
    /// A key decodes to text only, so a key's node properties are not kept with it; an anchored key is instead kept as
    /// a scalar row outside the tree, which an alias can refer to.
    /// </remarks>
    /// <exception cref="YamlFormatException">
    /// The key is an alias or a flow collection, a plain key begins with an indicator that cannot begin a plain scalar,
    /// or the key is longer than an implicit key may be.
    /// </exception>
    private YamlText ReadSimpleKey(out bool mergeKey)
    {
        mergeKey = false;
        int keyStart = _pos;
        string? anchor = null;
        string? tag = null;
        if (Peek() is (byte)'&' or (byte)'!')
        {
            anchor = TryReadAnchorAndTag(out tag);
            SkipSpaces();
        }

        int offset = _pos;
        byte c = Peek();

        // An alias cannot serve as a mapping key: the profile rejects it, at the alias, as it does a collection key.
        if (c == (byte)'*')
            throw ErrorAt(offset, YamlResourceStrings.Format_Invalid_YamlComplexKeyUnsupported);
        if (c == (byte)'"' || c == (byte)'\'')
        {
            int startLine = _line;
            YamlText quoted = c == (byte)'"' ? ReadDoubleQuoted(-1) : ReadSingleQuoted(-1);

            // An implicit key must occupy a single line.
            if (_line != startLine)
                throw Error(YamlResourceStrings.Format_Invalid_YamlMultilineImplicitKey);

            ThrowIfImplicitKeyTooLong(keyStart);
            if (anchor is not null)
                _ = NewText(quoted, c == (byte)'"' ? YamlScalarStyle.DoubleQuoted : YamlScalarStyle.SingleQuoted, offset, anchor, tag);

            return quoted;
        }

        // A flow collection in implicit-key position is a sequence or mapping key, which the profile rejects rather than
        // reading its brackets as the text of a scalar key.
        if (c is (byte)'[' or (byte)'{')
            throw Error(YamlResourceStrings.Format_Invalid_YamlComplexKeyUnsupported);

        // A plain key is a plain scalar, so it cannot begin with an indicator (production 126, ns-plain-first); a value
        // indicator at the start of the entry is an empty key instead.
        if (!(c == (byte)':' && IsBlankOrBreakOrEnd(PeekAt(1))) && !CanBeginPlainScalar(flow: false))
            throw Error(YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

        int start = _pos;
        while (true)
        {
            _pos = FindPlainLineStop(_pos);
            byte b = Peek();
            if (IsBreakOrEnd(b))
                break;

            if (b == (byte)':')
            {
                if (IsBlankOrBreakOrEnd(PeekAt(1)))
                    break;
            }
            else if (_pos > start && _source[_pos - 1] is (byte)' ' or (byte)'\t')
            {
                // A number sign after a space or tab begins a comment; the key stops at the space before it.
                _pos--;
                break;
            }

            _pos++;
        }

        int end = TrimmedEnd(start, _pos);

        ThrowIfImplicitKeyTooLong(keyStart);
        if (anchor is not null)
            _ = NewPlainScalar(start, end, anchor, tag);

        var text = new YamlText(start, end - start, decoded: false);
        mergeKey = tag is null && _source.AsSpan(start, end - start).SequenceEqual("<<"u8);
        return text;
    }

    /// <summary>
    /// Rejects an implicit key that is longer than YAML allows, counting its characters from its first node property or
    /// content character up to its value indicator.
    /// </summary>
    /// <param name="start">The byte offset at which the key, or its first node property, begins.</param>
    /// <exception cref="YamlFormatException">
    /// The key, with its properties, its quotes, and the spaces before its value indicator, is longer than
    /// <see cref="YamlLimits.MaxImplicitKeyLength" /> characters.
    /// </exception>
    private void ThrowIfImplicitKeyTooLong(int start)
    {
        int indicator = _pos;
        while (indicator < _length && _source[indicator] is (byte)' ' or (byte)'\t')
            indicator++;

        // Every character takes at least one byte, so only a key of more bytes than the limit can exceed it. The source
        // is valid UTF-8, so each character begins with exactly one byte that is not a continuation byte.
        if (indicator - start <= YamlLimits.MaxImplicitKeyLength)
            return;

        int characters = 0;
        for (int i = start; i < indicator; i++)
        {
            if ((_source[i] & 0xC0) != 0x80)
                characters++;
        }

        if (characters > YamlLimits.MaxImplicitKeyLength)
        {
            string message = string.Format(
                CultureInfo.CurrentCulture,
                YamlResourceStrings.Format_Invalid_YamlImplicitKeyTooLong,
                YamlLimits.MaxImplicitKeyLength);
            throw ErrorAt(start, message);
        }
    }

    /// <summary>
    /// Reads an optional anchor (<c>&amp;name</c>) and tag (<c>!tag</c>) node-property prefix.
    /// </summary>
    /// <param name="tag">When the method returns, the captured tag, or <see langword="null" />.</param>
    /// <param name="crossLines">
    /// Whether the node properties may be separated from each other and the node by line breaks (block context).
    /// </param>
    /// <param name="minIndent">
    /// The minimum column of a line the properties continue onto, when <paramref name="crossLines" /> is
    /// <see langword="true" />; a less-indented line belongs to an enclosing node.
    /// </param>
    /// <param name="flow">
    /// Whether the node is in flow context, where a comma or closing bracket directly after a property ends the node.
    /// </param>
    /// <returns>The captured anchor name, or <see langword="null" />.</returns>
    /// <exception cref="YamlFormatException">
    /// A property is repeated, has an empty name, or is not separated from the content that follows it, or an anchor
    /// names an anchor the document has already defined.
    /// </exception>
    private string? TryReadAnchorAndTag(out string? tag, bool crossLines = false, int minIndent = 0, bool flow = false)
    {
        string? anchor = null;
        tag = null;

        while (true)
        {
            if (crossLines)
            {
                // Separation on the current line may hold tabs; only a following line's indentation may not.
                SkipSpaces();
                if (IsBreakOrEnd(Peek()) || Peek() == (byte)'#')
                    SkipBlankCommentLines();

                if (CurrentColumn() < minIndent)
                    break;
            }
            else
            {
                SkipSpaces();
            }

            byte c = Peek();

            // In block context, properties followed on their line by an implicit key are the key's properties, not
            // those of the node being read.
            if (crossLines && c is (byte)'&' or (byte)'!' && PropertiesPrecedeImplicitKey())
                break;

            // A node carries at most one anchor and one tag.
            if (c == (byte)'&')
            {
                if (anchor is not null)
                    throw Error(YamlResourceStrings.Format_Invalid_YamlMultipleAnchors);

                int anchorOffset = _pos;
                anchor = ReadName(1);
                RequirePropertySeparation(flow);

                // A repeated name is reported here, where the anchor is written, since a node's row keeps the position
                // of its content rather than of its properties.
                if (!(_anchorNames ??= new HashSet<string>(StringComparer.Ordinal)).Add(anchor))
                {
                    throw ErrorAt(anchorOffset, string.Format(
                        CultureInfo.CurrentCulture, YamlResourceStrings.Format_Invalid_YamlDuplicateAnchor, anchor));
                }

                _lastPropertyLine = _line;
                continue;
            }

            if (c == (byte)'!')
            {
                if (tag is not null)
                    throw Error(YamlResourceStrings.Format_Invalid_YamlMultipleTags);

                tag = ReadTag();
                RequirePropertySeparation(flow);
                _lastPropertyLine = _line;
                continue;
            }

            break;
        }

        return anchor;
    }

    /// <summary>
    /// Determines whether the node properties at the cursor are followed on their line by an implicit mapping key,
    /// which makes them the key's properties rather than those of the node being read.
    /// </summary>
    /// <returns><see langword="true" /> when an implicit key follows the properties on their line.</returns>
    /// <remarks>
    /// The properties are skipped token by token, so an anchor name that ends in <c>:</c> keeps its colon, and only the
    /// token after them decides. A <c>: </c> inside a flow collection there does not make the line a mapping entry; a
    /// value indicator after the whole collection, on the same line, makes the collection an implicit key. An alias or
    /// a block scalar there is the node the properties apply to.
    /// </remarks>
    private bool PropertiesPrecedeImplicitKey()
    {
        int savePos = _pos;
        int saveLine = _line;
        int saveLineStart = _lineStart;
        try
        {
            while (Peek() is (byte)'&' or (byte)'!')
            {
                if (Peek() == (byte)'&')
                    _ = ReadName(1);
                else
                    _ = ReadTag();

                SkipSpaces();
            }

            byte c = Peek();
            if (c is (byte)'[' or (byte)'{')
            {
                if (!SkipFlowCollectionOnLine())
                    return false;

                SkipSpaces();
                return Peek() == (byte)':' && IsBlankOrBreakOrEnd(PeekAt(1));
            }

            if (IsBreakOrEnd(c) || c is (byte)'#' or (byte)'*' or (byte)'|' or (byte)'>')
                return false;

            // A block sequence entry or an explicit key indicator is not an implicit key.
            if (c is (byte)'-' or (byte)'?' && IsBlankOrBreakOrEnd(PeekAt(1)))
                return false;

            return ScanSimpleKeyHasColon();
        }
        finally
        {
            _pos = savePos;
            _line = saveLine;
            _lineStart = saveLineStart;
        }
    }

    /// <summary>
    /// Advances past a flow collection that opens at the cursor and closes on the same line, skipping its nested
    /// collections and quoted scalars, for probing.
    /// </summary>
    /// <returns>
    /// <see langword="true" /> when the collection closes on the line, with the cursor after its closing bracket;
    /// <see langword="false" /> when the line ends first.
    /// </returns>
    private bool SkipFlowCollectionOnLine()
    {
        int depth = 0;
        while (!IsBreakOrEnd(Peek()))
        {
            byte b = Peek();
            if (b is (byte)'"' or (byte)'\'')
            {
                if (!SkipQuotedOnLine(b))
                    return false;

                continue;
            }

            _pos++;
            if (b is (byte)'[' or (byte)'{')
            {
                depth++;
            }
            else if (b is (byte)']' or (byte)'}' && --depth == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Verifies that a node property just read is followed by white space, a line break, or the end of the input, or in
    /// flow context by the comma or closing bracket that ends the node.
    /// </summary>
    /// <param name="flow">Whether the property is in flow context.</param>
    /// <exception cref="YamlFormatException">The property is joined to the content that follows it.</exception>
    private void RequirePropertySeparation(bool flow)
    {
        byte c = Peek();
        if (IsBlankOrBreakOrEnd(c) || (flow && c is (byte)',' or (byte)']' or (byte)'}'))
            return;

        throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);
    }

    /// <summary>
    /// Parses an alias node (<c>*name</c>) and appends an unresolved alias row.
    /// </summary>
    /// <returns>The row index of the alias.</returns>
    private int ParseAlias()
    {
        int offset = _pos;
        string name = ReadName(1);
        int alias = _store.AddName(name);
        ref YamlReaderRow row = ref _store.AddRow(YamlReaderNodeKind.Alias, offset, out int index);
        row.ScalarStyle = YamlScalarStyle.Plain;
        row.AliasName = alias;
        _documentHasAliases = true;
        return index;
    }

    /// <summary>
    /// Reads an anchor or alias name beginning after the given indicator length.
    /// </summary>
    /// <param name="skip">The number of indicator bytes to consume before the name.</param>
    /// <returns>The decoded name.</returns>
    /// <exception cref="YamlFormatException">The name is empty.</exception>
    private string ReadName(int skip)
    {
        int indicator = _pos;
        for (int i = 0; i < skip; i++)
            Advance();

        int start = _pos;
        _pos = FindNameStop(start, s_nameStops);

        if (_pos == start)
            throw ErrorAt(indicator, YamlResourceStrings.Format_Invalid_YamlInvalidAnchorName);

        return Utf8(start, _pos - start);
    }

    /// <summary>
    /// Reads a tag node property: a verbatim tag to its closing <c>&gt;</c>, or a shorthand tag up to the next
    /// separator or flow indicator.
    /// </summary>
    /// <returns>The captured tag text.</returns>
    /// <exception cref="YamlFormatException">A verbatim tag has no closing <c>&gt;</c>.</exception>
    private string ReadTag()
    {
        int start = _pos;

        // A verbatim tag may hold any URI character, commas and brackets included, so only its '>' ends it.
        if (PeekAt(1) == (byte)'<')
        {
            _pos = FindNameStop(_pos + 2, s_verbatimTagStops);
            if (Peek() != (byte)'>')
                throw ErrorAt(start, YamlResourceStrings.Format_Invalid_YamlInvalidTag);

            _pos++;
            return Utf8(start, _pos - start);
        }

        _pos = FindNameStop(_pos, s_nameStops);
        return Utf8(start, _pos - start);
    }

    /// <summary>
    /// Finds the first byte at or after an offset that ends a node property.
    /// </summary>
    /// <param name="offset">The byte offset at which the search begins, at most the source length.</param>
    /// <param name="stops">The bytes that end the property.</param>
    /// <returns>The byte offset of that byte, or the source length when no such byte follows.</returns>
    /// <remarks>
    /// The source holds no NUL byte, so the property ends exactly where a scan that also stops at the end-of-input
    /// sentinel stops.
    /// </remarks>
    private int FindNameStop(int offset, SearchValues<byte> stops)
    {
        int stop = _source.AsSpan(offset, _length - offset).IndexOfAny(stops);
        return stop < 0 ? _length : offset + stop;
    }

    /// <summary>
    /// Appends a child row to a container, maintaining the sibling chain and child count.
    /// </summary>
    /// <param name="parent">The container row index.</param>
    /// <param name="child">The child row index.</param>
    private void AppendChild(int parent, int child)
    {
        ref YamlReaderRow p = ref _store[parent];
        if (p.FirstChild < 0)
            p.FirstChild = child;
        else
            _store[p.LastChild].NextSibling = child;

        p.LastChild = child;
        p.ChildCount++;
    }

    /// <summary>
    /// Creates a scalar row with a non-string payload (null, boolean, integer, or float).
    /// </summary>
    /// <param name="kind">The resolved value kind.</param>
    /// <param name="bits">The packed payload.</param>
    /// <param name="style">The scalar presentation style.</param>
    /// <param name="offset">The byte offset where the scalar begins.</param>
    /// <param name="anchor">The anchor name, or <see langword="null" />.</param>
    /// <param name="tag">The tag, or <see langword="null" />.</param>
    /// <returns>The row index of the scalar.</returns>
    private int NewScalar(YamlValueKind kind, long bits, YamlScalarStyle style, int offset, string? anchor, string? tag)
    {
        int anchorName = anchor is null ? 0 : _store.AddName(anchor);
        int tagName = tag is null ? 0 : _store.AddName(tag);
        ref YamlReaderRow row = ref _store.AddRow(YamlReaderNodeKind.Scalar, offset, out int index);
        row.ValueKind = kind;
        row.ScalarStyle = style;
        row.ScalarBits = bits;
        SetProperties(ref row, anchorName, tagName);
        return index;
    }

    /// <summary>
    /// Creates a single-line plain scalar row from its source text, resolving the text's implicit type under the active
    /// schema. A scalar that resolves to a value other than a string keeps the length of its text, so that a tag or a
    /// mapping key can read it as written; a string keeps its text as a span of the source.
    /// </summary>
    /// <param name="start">The byte offset of the scalar's first content byte, where the scalar begins.</param>
    /// <param name="end">The byte offset just past the scalar's last content byte.</param>
    /// <param name="anchor">The anchor name, or <see langword="null" />.</param>
    /// <param name="tag">The tag, or <see langword="null" />.</param>
    /// <returns>The row index of the scalar.</returns>
    private int NewPlainScalar(int start, int end, string? anchor, string? tag)
    {
        YamlValueKind kind = YamlScalarResolver.Resolve(_source.AsSpan(start, end - start), _version, out long bits);
        if (kind == YamlValueKind.String)
            return NewText(new YamlText(start, end - start, decoded: false), YamlScalarStyle.Plain, start, anchor, tag);

        int row = NewScalar(kind, bits, YamlScalarStyle.Plain, start, anchor, tag);
        _store[row].SourceLength = end - start;
        return row;
    }

    /// <summary>
    /// Creates a string scalar row whose text is a span of the source or of the decoded text.
    /// </summary>
    /// <param name="text">The scalar's text.</param>
    /// <param name="style">The scalar presentation style.</param>
    /// <param name="offset">The byte offset where the scalar begins.</param>
    /// <param name="anchor">The anchor name, or <see langword="null" />.</param>
    /// <param name="tag">The tag, or <see langword="null" />.</param>
    /// <returns>The row index of the scalar.</returns>
    private int NewText(YamlText text, YamlScalarStyle style, int offset, string? anchor, string? tag)
    {
        int row = NewScalar(YamlValueKind.String, 0, style, offset, anchor, tag);
        _store[row].SetText(text);
        return row;
    }

    /// <summary>
    /// Creates a container row (sequence or mapping).
    /// </summary>
    /// <param name="kind">The container kind.</param>
    /// <param name="offset">The byte offset where the container begins.</param>
    /// <param name="anchor">The anchor name, or <see langword="null" />.</param>
    /// <param name="tag">The tag, or <see langword="null" />.</param>
    /// <returns>The row index of the container.</returns>
    private int NewContainer(YamlReaderNodeKind kind, int offset, string? anchor, string? tag)
    {
        int anchorName = anchor is null ? 0 : _store.AddName(anchor);
        int tagName = tag is null ? 0 : _store.AddName(tag);
        ref YamlReaderRow row = ref _store.AddRow(kind, offset, out int index);
        row.ScalarStyle = YamlScalarStyle.Any;
        SetProperties(ref row, anchorName, tagName);
        return index;
    }

    /// <summary>
    /// Records the anchor and tag of a new node, which few nodes have.
    /// </summary>
    /// <param name="row">The node's row.</param>
    /// <param name="anchorName">The one-based index of the anchor's name, or zero for none.</param>
    /// <param name="tagName">The one-based index of the tag's name, or zero for none.</param>
    private void SetProperties(ref YamlReaderRow row, int anchorName, int tagName)
    {
        if (anchorName != 0)
            _store.SetAnchor(ref row, anchorName);

        if (tagName != 0)
        {
            _store.SetTag(ref row, tagName);
            _documentHasTags = true;
        }
    }

    /// <summary>
    /// Decodes a UTF-8 span from the source into a string.
    /// </summary>
    /// <param name="start">The start byte offset.</param>
    /// <param name="length">The byte length.</param>
    /// <returns>The decoded string.</returns>
    private string Utf8(int start, int length) =>
        length <= 0 ? string.Empty : Encoding.UTF8.GetString(_source, start, length);
}
