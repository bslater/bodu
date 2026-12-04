// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.Scalars.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Scalar parsing for the YAML parser: plain scalars (with multi-line folding and implicit type resolution), single-
/// and double-quoted scalars (with escapes and folding), and literal and folded block scalars with chomping.
/// </summary>
/// <remarks>
/// A scalar whose text is its source as written is recorded as a span of the source. Every other scalar is decoded into
/// the store's decoded-text buffer as UTF-8: the source between the escapes, folds and indentation is valid UTF-8 and
/// is split only at ASCII bytes, and every escape decodes to a Unicode scalar value, so the decoded bytes are exactly
/// the UTF-8 of the text the scalar denotes.
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>The bytes that end the verbatim run at the start of a double-quoted scalar: its closing quote, an escape, and a line break.</summary>
    private static readonly SearchValues<byte> s_doubleQuotedStops = SearchValues.Create("\"\\\n\r"u8);

    /// <summary>The bytes that end a run of a single-quoted scalar's content: its quote and a line break.</summary>
    private static readonly SearchValues<byte> s_singleQuotedStops = SearchValues.Create("'\n\r"u8);

    /// <summary>Indicates whether the most recent plain-scalar line scan stopped at a trailing comment, ending the scalar.</summary>
    private bool _plainCommentTerminated;

    /// <summary>The lines of the block scalar being read, reused by each block scalar the parser reads.</summary>
    private List<BlockLine>? _blockLines;

    /// <summary>
    /// Parses a scalar node in block context, dispatching to quoted or plain parsing, and resolves the implicit type of
    /// single-line plain scalars.
    /// </summary>
    /// <param name="minIndent">The minimum continuation indentation for a multi-line plain scalar.</param>
    /// <returns>The row index of the scalar.</returns>
    private int ParseBlockScalarPlainOrQuoted(int minIndent)
    {
        int offset = _pos;
        byte c = Peek();

        if (c == (byte)'"')
        {
            int row = NewText(ReadDoubleQuoted(minIndent), YamlScalarStyle.DoubleQuoted, offset, null, null);
            SkipLineTrailing();
            return row;
        }

        if (c == (byte)'\'')
        {
            int row = NewText(ReadSingleQuoted(minIndent), YamlScalarStyle.SingleQuoted, offset, null, null);
            SkipLineTrailing();
            return row;
        }

        if (!CanBeginPlainScalar(flow: false))
            throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

        return ReadPlainBlock(minIndent, offset);
    }

    /// <summary>
    /// Determines whether the byte at the cursor may begin a plain scalar (production 126, <c>ns-plain-first</c>): any
    /// character but an indicator, or <c>-</c>, <c>?</c> or <c>:</c> followed by a character that may continue a plain
    /// scalar.
    /// </summary>
    /// <param name="flow">Whether the scalar is in flow context, where a flow indicator cannot continue it.</param>
    /// <returns><see langword="true" /> when a plain scalar may begin at the cursor.</returns>
    private bool CanBeginPlainScalar(bool flow)
    {
        byte c = Peek();
        if (c is (byte)'-' or (byte)'?' or (byte)':')
            return flow ? !IsFlowColonStop(PeekAt(1)) : !IsBlankOrBreakOrEnd(PeekAt(1));

        return c is not ((byte)',' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'#' or (byte)'&'
            or (byte)'*' or (byte)'!' or (byte)'|' or (byte)'>' or (byte)'\'' or (byte)'"' or (byte)'%' or (byte)'@'
            or (byte)'`');
    }

    /// <summary>
    /// Reads a plain scalar in block context, folding continuation lines and resolving its implicit type.
    /// </summary>
    /// <param name="minIndent">The minimum continuation indentation.</param>
    /// <param name="offset">The byte offset where the scalar begins.</param>
    /// <returns>The row index of the scalar.</returns>
    /// <remarks>
    /// A scalar on one line keeps its text as a span of the source; one folded over several lines is decoded, a line
    /// break between two lines folding into a space and each blank line into a line feed.
    /// </remarks>
    private int ReadPlainBlock(int minIndent, int offset)
    {
        int firstStart = _pos;
        int firstEnd = ScanPlainLineEnd();

        // The start of the folded text in the decoded-text buffer, or -1 while the scalar is on one line.
        int textStart = -1;

        // A trailing comment terminates a plain scalar; it cannot continue onto following lines.
        while (!_plainCommentTerminated)
        {
            int savePos = _pos;
            int saveLine = _line;
            int saveLineStart = _lineStart;

            // Most scalars end at a following line that is less indented, which is decided without consuming anything.
            if (AtEnd || EndsBeforeLessIndentedLine(_pos, minIndent))
                break;

            Advance(); // consume the line break ending the previous content line

            int blanks = 0;
            while (true)
            {
                // Only spaces indent a continuation line; a tab after them is separation, so a line indented by too
                // few spaces before a tab ends the scalar.
                int lineStart = _pos;
                int p = _pos;
                while (p < _length && _source[p] == (byte)' ')
                    p++;

                int indentation = p - lineStart;
                while (p < _length && _source[p] is (byte)' ' or (byte)'\t')
                    p++;

                bool blank = p >= _length || _source[p] is (byte)'\n' or (byte)'\r';
                if (blank)
                {
                    if (p >= _length)
                    {
                        _pos = p;
                        break;
                    }

                    _pos = p;
                    Advance();
                    blanks++;
                    continue;
                }

                _pos = p;

                if (indentation < minIndent || AtDocumentBoundary() || _source[p] == (byte)'#')
                {
                    _pos = savePos;
                    _line = saveLine;
                    _lineStart = saveLineStart;
                    goto done;
                }

                // A continuation line that is itself a structural indicator ends the scalar.
                break;
            }

            if (AtEnd)
            {
                _pos = savePos;
                _line = saveLine;
                _lineStart = saveLineStart;
                break;
            }

            if (textStart < 0)
            {
                textStart = _store.TextLength;
                _store.AppendSourceText(firstStart, firstEnd - firstStart);
            }

            if (blanks == 0)
                _store.AppendText((byte)' ');
            else
                _store.AppendText((byte)'\n', blanks);

            int contStart = _pos;
            int contEnd = ScanPlainLineEnd();
            _store.AppendSourceText(contStart, contEnd - contStart);

            if (_plainCommentTerminated)
                break;
        }

    done:
        if (textStart < 0)
            return NewPlainScalar(firstStart, firstEnd, null, null);

        return NewText(new YamlText(textStart, _store.TextLength - textStart, decoded: true), YamlScalarStyle.Plain, offset, null, null);
    }

    /// <summary>
    /// Determines whether the line after a line break ends a block plain scalar at once: it is the end of the input, or
    /// a content line indented by fewer spaces than the scalar's continuation lines must be.
    /// </summary>
    /// <param name="lineBreak">The byte offset of the line break that ends the scalar's line.</param>
    /// <param name="minIndent">The minimum continuation indentation.</param>
    /// <returns>
    /// <see langword="true" /> when the scalar ends before the next line; <see langword="false" /> when the full
    /// continuation check must decide, which it does for a line indented far enough, a blank line, and a line whose
    /// indentation reaches a tab.
    /// </returns>
    /// <remarks>
    /// The full check would consume the line break, measure the line's indentation, find it short of the minimum, and
    /// restore the cursor, so answering early leaves the cursor exactly where the full check leaves it.
    /// </remarks>
    private bool EndsBeforeLessIndentedLine(int lineBreak, int minIndent)
    {
        ReadOnlySpan<byte> source = _source.AsSpan(0, _length);
        int lineStart = lineBreak + (source[lineBreak] == (byte)'\r' && (uint)(lineBreak + 1) < (uint)source.Length && source[lineBreak + 1] == (byte)'\n' ? 2 : 1);
        int limit = Math.Min(source.Length, lineStart + Math.Max(minIndent, 0));
        int p = lineStart;
        while (p < limit && source[p] == (byte)' ')
            p++;

        if (p == source.Length)
            return true;

        return p - lineStart < minIndent && source[p] is not ((byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r');
    }

    /// <summary>
    /// Advances the cursor to the end of the current plain-scalar line (before the line break), stopping at an inline
    /// comment, and returns the byte offset just past the last non-space content byte.
    /// </summary>
    /// <returns>The byte offset of the end of the trimmed content.</returns>
    /// <exception cref="YamlFormatException">
    /// A value indicator, a colon followed by white space, a line break or the end of the input, stands on the line.
    /// </exception>
    private int ScanPlainLineEnd()
    {
        _plainCommentTerminated = false;
        int start = _pos;
        while (true)
        {
            _pos = FindPlainLineStop(_pos);
            byte b = Peek();
            if (IsBreakOrEnd(b))
                break;

            if (b == (byte)'#')
            {
                if (_pos > start && _source[_pos - 1] is (byte)' ' or (byte)'\t')
                {
                    _pos--;
                    _plainCommentTerminated = true;
                    break;
                }
            }
            else if (IsBlankOrBreakOrEnd(PeekAt(1)))
            {
                // A plain scalar holds a colon only before a character that can continue it (production 130,
                // ns-plain-char); a colon before white space, a line break or the end of the input is a value
                // indicator, which cannot appear inside it.
                throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);
            }

            _pos++;
        }

        int end = TrimmedEnd(start, _pos);

        // If we stopped at an inline comment, advance to the line break so the caller can fold correctly.
        if (_plainCommentTerminated)
        {
            int lineBreak = _source.AsSpan(_pos, _length - _pos).IndexOfAny((byte)0, (byte)'\n', (byte)'\r');
            _pos = lineBreak < 0 ? _length : _pos + lineBreak;
        }

        return end;
    }

    /// <summary>
    /// Reads a single-quoted scalar, decoding doubled quotes and folding line breaks.
    /// </summary>
    /// <param name="minIndent">The minimum indentation required of continuation lines.</param>
    /// <returns>The scalar's text: a span of the source when it closes on its line without a doubled quote.</returns>
    /// <exception cref="YamlFormatException">The scalar is not terminated.</exception>
    private YamlText ReadSingleQuoted(int minIndent)
    {
        Advance(); // opening quote

        // A scalar that closes on its line without a doubled quote - the usual case - is exactly its source bytes, so
        // it is found in one search; any other scalar is decoded from where that search stopped.
        int start = _pos;
        ReadOnlySpan<byte> rest = _source.AsSpan(start, _length - start);
        int stop = rest.IndexOfAny(s_singleQuotedStops);
        if (stop >= 0 && rest[stop] == (byte)'\'' && (stop + 1 == rest.Length || rest[stop + 1] != (byte)'\''))
        {
            _pos = start + stop + 1;
            return new YamlText(start, stop, decoded: false);
        }

        int verbatim = stop < 0 ? rest.Length : stop;
        int textStart = _store.TextLength;
        _store.AppendSourceText(start, verbatim);
        _pos = start + verbatim;
        int pendingBreaks = 0;

        while (true)
        {
            if (AtEnd)
                throw Error(YamlResourceStrings.Format_Invalid_YamlUnterminatedScalar);

            byte b = Peek();
            if (b == (byte)'\'')
            {
                if (PeekAt(1) == (byte)'\'')
                {
                    FlushFold(ref pendingBreaks);
                    _store.AppendText((byte)'\'');
                    Advance();
                    Advance();
                    continue;
                }

                FlushFold(ref pendingBreaks);
                Advance();
                break;
            }

            if (b is (byte)'\n' or (byte)'\r')
            {
                TrimTrailingInlineSpace(textStart);
                Advance();
                if (IsBoundaryAt(_pos))
                    throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

                RequireQuotedContinuationIndent(minIndent);
                pendingBreaks++;
                SkipSpaces();
                continue;
            }

            // Every byte up to the next quote or line break is content, so the run is copied at once.
            FlushFold(ref pendingBreaks);
            _pos = CopyContentRun(_pos, s_singleQuotedStops);
        }

        return new YamlText(textStart, _store.TextLength - textStart, decoded: true);
    }

    /// <summary>
    /// Reads a double-quoted scalar, decoding backslash escapes and folding line breaks.
    /// </summary>
    /// <param name="minIndent">The minimum indentation required of continuation lines.</param>
    /// <returns>The scalar's text: a span of the source when it closes on its line without an escape.</returns>
    /// <exception cref="YamlFormatException">The scalar is not terminated or contains an invalid escape.</exception>
    private YamlText ReadDoubleQuoted(int minIndent)
    {
        Advance(); // opening quote

        // A scalar that closes on its line without an escape - the usual case - is exactly its source bytes, so it is
        // found in one search; any other scalar is decoded from where that search stopped.
        int start = _pos;
        ReadOnlySpan<byte> rest = _source.AsSpan(start, _length - start);
        int stop = rest.IndexOfAny(s_doubleQuotedStops);
        if (stop >= 0 && rest[stop] == (byte)'"')
        {
            _pos = start + stop + 1;
            return new YamlText(start, stop, decoded: false);
        }

        int verbatim = stop < 0 ? rest.Length : stop;
        int textStart = _store.TextLength;
        _store.AppendSourceText(start, verbatim);
        _pos = start + verbatim;
        int pendingBreaks = 0;

        // Bytes contributed by an escape are content and must survive trailing-whitespace folding; the protected end
        // marks how far into the decoded text such bytes reach.
        int protectedEnd = textStart;

        while (true)
        {
            if (AtEnd)
                throw Error(YamlResourceStrings.Format_Invalid_YamlUnterminatedScalar);

            byte b = Peek();
            if (b == (byte)'"')
            {
                FlushFold(ref pendingBreaks);
                Advance();
                break;
            }

            if (b == (byte)'\\')
            {
                byte next = PeekAt(1);
                if (next is (byte)'\n' or (byte)'\r')
                {
                    // Escaped line break: line continuation with no folded space. The continuation line must satisfy
                    // the same boundary and indentation rules as an ordinary folded line.
                    Advance();
                    Advance();
                    if (IsBoundaryAt(_pos))
                        throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

                    RequireQuotedContinuationIndent(minIndent);
                    pendingBreaks = 0;
                    SkipSpaces();
                    continue;
                }

                FlushFold(ref pendingBreaks);
                Advance();
                ReadEscape();
                protectedEnd = _store.TextLength;
                continue;
            }

            if (b is (byte)'\n' or (byte)'\r')
            {
                TrimTrailingInlineSpace(protectedEnd);
                Advance();
                if (IsBoundaryAt(_pos))
                    throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlUnexpectedContent);

                RequireQuotedContinuationIndent(minIndent);
                pendingBreaks++;
                SkipSpaces();
                continue;
            }

            // Every byte up to the next quote, escape or line break is content, so the run is copied at once.
            FlushFold(ref pendingBreaks);
            _pos = CopyContentRun(_pos, s_doubleQuotedStops);
        }

        return new YamlText(textStart, _store.TextLength - textStart, decoded: true);
    }

    /// <summary>
    /// Copies the quoted-scalar content from a byte offset up to the next stop byte, or to the end of the source, into
    /// the decoded text.
    /// </summary>
    /// <param name="offset">The byte offset of the first content byte, which is not a stop byte.</param>
    /// <param name="stops">The bytes that end the run.</param>
    /// <returns>The byte offset of the stop byte that ends the run, or the source length.</returns>
    private int CopyContentRun(int offset, SearchValues<byte> stops)
    {
        int run = _source.AsSpan(offset, _length - offset).IndexOfAny(stops);
        int end = run < 0 ? _length : offset + run;
        _store.AppendSourceText(offset, end - offset);
        return end;
    }

    /// <summary>
    /// Decodes a single backslash escape sequence following the backslash and appends it to the decoded text.
    /// </summary>
    /// <exception cref="YamlFormatException">The escape sequence is not valid.</exception>
    private void ReadEscape()
    {
        byte e = Peek();
        Advance();
        switch (e)
        {
            case (byte)'0': _store.AppendText(0); break;
            case (byte)'a': _store.AppendText(0x07); break;
            case (byte)'b': _store.AppendText(0x08); break;
            case (byte)'t' or (byte)'\t': _store.AppendText((byte)'\t'); break;
            case (byte)'n': _store.AppendText((byte)'\n'); break;
            case (byte)'v': _store.AppendText(0x0B); break;
            case (byte)'f': _store.AppendText(0x0C); break;
            case (byte)'r': _store.AppendText((byte)'\r'); break;
            case (byte)'e': _store.AppendText(0x1B); break;
            case (byte)' ': _store.AppendText((byte)' '); break;
            case (byte)'"': _store.AppendText((byte)'"'); break;
            case (byte)'/': _store.AppendText((byte)'/'); break;
            case (byte)'\\': _store.AppendText((byte)'\\'); break;
            case (byte)'N': AppendRune(0x85); break;
            case (byte)'_': AppendRune(0xA0); break;
            case (byte)'L': AppendRune(0x2028); break;
            case (byte)'P': AppendRune(0x2029); break;
            case (byte)'x': AppendRune(ValidateEscapeCodePoint(ReadHex(2))); break;
            case (byte)'u': AppendRune(ReadUtf16Escape()); break;
            case (byte)'U': AppendRune(ValidateEscapeCodePoint(ReadHex(8))); break;
            default: throw Error(YamlResourceStrings.Format_Invalid_YamlInvalidEscape);
        }
    }

    /// <summary>
    /// Reads a fixed number of hexadecimal digits as a code point.
    /// </summary>
    /// <param name="count">The number of hexadecimal digits to read.</param>
    /// <returns>The parsed code point.</returns>
    /// <exception cref="YamlFormatException">A digit is missing or not hexadecimal.</exception>
    private int ReadHex(int count)
    {
        int value = 0;
        for (int i = 0; i < count; i++)
        {
            byte b = Peek();
            int d = b switch
            {
                >= (byte)'0' and <= (byte)'9' => b - (byte)'0',
                >= (byte)'a' and <= (byte)'f' => b - (byte)'a' + 10,
                >= (byte)'A' and <= (byte)'F' => b - (byte)'A' + 10,
                _ => -1,
            };

            if (d < 0)
                throw Error(YamlResourceStrings.Format_Invalid_YamlInvalidEscape);

            value = (value << 4) | d;
            Advance();
        }

        return value;
    }

    /// <summary>
    /// Reads the four hexadecimal digits of a 16-bit Unicode escape, combining a high surrogate with the low-surrogate
    /// escape that must follow it directly, as JSON writes a character outside the Basic Multilingual Plane.
    /// </summary>
    /// <returns>The decoded code point.</returns>
    /// <exception cref="YamlFormatException">
    /// The escape is a lone low surrogate, or a high surrogate not followed directly by a low-surrogate escape.
    /// </exception>
    private int ReadUtf16Escape()
    {
        int unit = ReadHex(4);
        if (unit is < 0xD800 or > 0xDBFF)
            return ValidateEscapeCodePoint(unit);

        if (Peek() != (byte)'\\' || PeekAt(1) != (byte)'u')
            throw Error(YamlResourceStrings.Format_Invalid_YamlInvalidEscape);

        Advance();
        Advance();
        int low = ReadHex(4);
        if (low is < 0xDC00 or > 0xDFFF)
            throw Error(YamlResourceStrings.Format_Invalid_YamlInvalidEscape);

        return 0x10000 + ((unit - 0xD800) << 10) + (low - 0xDC00);
    }

    /// <summary>
    /// Validates that a Unicode escape resolves to a legal scalar value, rejecting surrogates and out-of-range code
    /// points.
    /// </summary>
    /// <param name="codePoint">The decoded escape code point.</param>
    /// <returns>The validated code point.</returns>
    /// <exception cref="YamlFormatException">
    /// The code point is not a Unicode scalar value: a surrogate (<c>U+D800</c>-<c>U+DFFF</c>), a value above
    /// <c>U+10FFFF</c>, or a negative value, which is what <see cref="ReadHex" /> makes of eight hexadecimal digits
    /// from <c>80000000</c> up.
    /// </exception>
    /// <remarks>
    /// A negative code point was once accepted and written as its lowest byte, so that <c>\U80000041</c> read as
    /// <c>A</c> (bslater/bodu#1405).
    /// </remarks>
    private int ValidateEscapeCodePoint(int codePoint)
    {
        if (!Rune.IsValid(codePoint))
            throw Error(YamlResourceStrings.Format_Invalid_YamlInvalidEscape);

        return codePoint;
    }

    /// <summary>
    /// Appends a Unicode code point to the decoded text as UTF-8.
    /// </summary>
    /// <param name="codePoint">The code point to encode.</param>
    private void AppendRune(int codePoint)
    {
        if (codePoint <= 0x7F)
        {
            _store.AppendText((byte)codePoint);
        }
        else if (codePoint <= 0x7FF)
        {
            _store.AppendText((byte)(0xC0 | (codePoint >> 6)));
            _store.AppendText((byte)(0x80 | (codePoint & 0x3F)));
        }
        else if (codePoint <= 0xFFFF)
        {
            _store.AppendText((byte)(0xE0 | (codePoint >> 12)));
            _store.AppendText((byte)(0x80 | ((codePoint >> 6) & 0x3F)));
            _store.AppendText((byte)(0x80 | (codePoint & 0x3F)));
        }
        else
        {
            _store.AppendText((byte)(0xF0 | (codePoint >> 18)));
            _store.AppendText((byte)(0x80 | ((codePoint >> 12) & 0x3F)));
            _store.AppendText((byte)(0x80 | ((codePoint >> 6) & 0x3F)));
            _store.AppendText((byte)(0x80 | (codePoint & 0x3F)));
        }
    }

    /// <summary>
    /// Emits the folded separator for accumulated line breaks: a space for one, newlines for more.
    /// </summary>
    /// <param name="pendingBreaks">The number of accumulated line breaks; reset to zero on return.</param>
    private void FlushFold(ref int pendingBreaks)
    {
        if (pendingBreaks == 0)
            return;

        if (pendingBreaks == 1)
            _store.AppendText((byte)' ');
        else
            _store.AppendText((byte)'\n', pendingBreaks - 1);

        pendingBreaks = 0;
    }

    /// <summary>
    /// Validates the indentation of a quoted-scalar continuation line: it must use spaces only and be indented more
    /// than the scalar's parent node.
    /// </summary>
    /// <param name="minIndent">
    /// The minimum content column for a continuation line, or a negative value to skip the check.
    /// </param>
    /// <exception cref="YamlFormatException">
    /// A continuation line uses a tab for indentation or is under-indented.
    /// </exception>
    private void RequireQuotedContinuationIndent(int minIndent)
    {
        if (minIndent <= 0)
            return;

        int p = _pos;
        int spaces = 0;
        while (p < _length && spaces < minIndent && _source[p] == (byte)' ')
        {
            p++;
            spaces++;
        }

        // A blank line imposes no indentation requirement.
        if (p >= _length || _source[p] is (byte)'\n' or (byte)'\r')
            return;

        // A tab within the required indentation, or too few indentation spaces, under-indents the continuation.
        if (_source[p] == (byte)'\t' && spaces < minIndent)
            throw ErrorAt(p, YamlResourceStrings.Format_Invalid_YamlTabIndentation);

        if (spaces < minIndent)
            throw ErrorAt(_pos, YamlResourceStrings.Format_Invalid_YamlInvalidIndentation);
    }

    /// <summary>
    /// Removes trailing literal space and tab bytes from the decoded text before a folded line break, without trimming
    /// below the protected end (which marks bytes contributed by an escape and therefore part of the content).
    /// </summary>
    /// <param name="protectedEnd">The decoded-text offset below which trimming must not reach.</param>
    private void TrimTrailingInlineSpace(int protectedEnd)
    {
        byte[] text = _store.TextBuffer;
        int length = _store.TextLength;
        while (length > protectedEnd && text[length - 1] is (byte)' ' or (byte)'\t')
            length--;

        _store.TextLength = length;
    }

    /// <summary>
    /// Parses a literal (<c>|</c>) or folded (<c>&gt;</c>) block scalar, including the chomping and indentation
    /// indicators in the header, and applies the indentation and chomping rules to the collected lines.
    /// </summary>
    /// <param name="parentIndent">The indentation of the node that introduces the block scalar.</param>
    /// <param name="anchor">The anchor captured for the scalar, or <see langword="null" />.</param>
    /// <param name="tag">The tag captured for the scalar, or <see langword="null" />.</param>
    /// <returns>The row index of the scalar.</returns>
    private int ParseBlockScalar(int parentIndent, string? anchor, string? tag)
    {
        int offset = _pos;
        bool folded = Peek() == (byte)'>';
        Advance();

        int explicitIndent = 0;
        YamlBlockChomping chomping = YamlBlockChomping.Clip;
        for (int i = 0; i < 2; i++)
        {
            byte b = Peek();
            if (b is >= (byte)'1' and <= (byte)'9')
            {
                explicitIndent = b - (byte)'0';
                Advance();
            }
            else if (b == (byte)'+')
            {
                chomping = YamlBlockChomping.Keep;
                Advance();
            }
            else if (b == (byte)'-')
            {
                chomping = YamlBlockChomping.Strip;
                Advance();
            }
            else
            {
                break;
            }
        }

        SkipLineTrailing(); // consume the rest of the header line and its break

        // Each raw line records whether it was blank and its leading-space count, so a blank line's content beyond the
        // (possibly later-detected) content indentation can be preserved once that indentation is known.
        List<BlockLine> raw = _blockLines ??= [];
        raw.Clear();
        int contentIndent = explicitIndent > 0 ? parentIndent + explicitIndent : -1;

        while (!AtEnd)
        {
            int lineStart = _pos;
            int p = _pos;
            while (p < _length && _source[p] == (byte)' ')
                p++;

            int spaces = p - lineStart;
            bool blank = p >= _length || _source[p] is (byte)'\n' or (byte)'\r';

            // A tab at or below the parent indentation cannot serve as block-scalar indentation.
            if (!blank && _source[p] == (byte)'\t' && spaces <= parentIndent)
                throw ErrorAt(p, YamlResourceStrings.Format_Invalid_YamlTabIndentation);

            if (!blank)
            {
                // A line no more indented than the parent (including a document marker) ends the block scalar.
                if (spaces <= parentIndent || (spaces == 0 && IsBoundaryAt(p)))
                {
                    _pos = lineStart;
                    break;
                }

                if (contentIndent < 0)
                    contentIndent = spaces;

                if (spaces < contentIndent)
                {
                    _pos = lineStart;
                    break;
                }
            }

            int lineBreak = _source.AsSpan(p, _length - p).IndexOfAny((byte)'\n', (byte)'\r');
            int lineEnd = lineBreak < 0 ? _length : p + lineBreak;

            raw.Add(new BlockLine(blank, lineStart, lineEnd, spaces));

            _pos = lineEnd;
            if (!AtEnd)
                Advance();
        }

        // A leading empty line must not be more indented than the detected content indentation.
        if (contentIndent >= 0)
        {
            foreach (BlockLine line in raw)
            {
                if (!line.Blank)
                    break;

                if (line.Spaces > contentIndent)
                    throw ErrorAt(line.Start, YamlResourceStrings.Format_Invalid_YamlInvalidBlockScalar);
            }
        }

        int textStart = _store.TextLength;
        if (folded)
            AssembleFolded(raw, contentIndent);
        else
            AssembleLiteral(raw, contentIndent);

        ApplyChomping(textStart, chomping);
        raw.Clear();
        var text = new YamlText(textStart, _store.TextLength - textStart, decoded: true);
        return NewText(text, folded ? YamlScalarStyle.Folded : YamlScalarStyle.Literal, offset, anchor, tag);
    }

    /// <summary>
    /// Determines whether a document boundary marker begins at the given source offset.
    /// </summary>
    /// <param name="p">The byte offset to test.</param>
    /// <returns><see langword="true" /> when <c>---</c> or <c>...</c> begins at the offset.</returns>
    private bool IsBoundaryAt(int p)
    {
        if (p + 3 > _length)
            return false;

        byte b = _source[p];
        if (b is not ((byte)'-' or (byte)'.'))
            return false;

        if (_source[p + 1] != b || _source[p + 2] != b)
            return false;

        return p + 3 == _length || _source[p + 3] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\r';
    }

    /// <summary>
    /// Appends a block scalar line's text to the decoded text: a content line's text after its content indentation, or
    /// a blank line's spaces beyond it.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="contentIndent">
    /// The block scalar's content indentation, or <c>-1</c> when it has no content line.
    /// </param>
    private void AppendBlockLine(BlockLine line, int contentIndent)
    {
        if (line.Blank)
        {
            if (contentIndent >= 0 && line.Spaces > contentIndent)
                _store.AppendText((byte)' ', line.Spaces - contentIndent);

            return;
        }

        int contentStart = line.Start + contentIndent;
        _store.AppendSourceText(contentStart, line.End - contentStart);
    }

    /// <summary>
    /// Assembles the collected lines of a literal block scalar into the decoded text, each line followed by a line
    /// feed.
    /// </summary>
    /// <param name="lines">The content lines, each flagged as blank and carrying its source span.</param>
    /// <param name="contentIndent">
    /// The block scalar's content indentation, or <c>-1</c> when it has no content line.
    /// </param>
    private void AssembleLiteral(List<BlockLine> lines, int contentIndent)
    {
        foreach (BlockLine line in lines)
        {
            AppendBlockLine(line, contentIndent);
            _store.AppendText((byte)'\n');
        }
    }

    /// <summary>
    /// Assembles the collected lines of a folded block scalar into the decoded text, folding the line break between two
    /// content lines into a space unless either is more indented, and ending with every trailing line break.
    /// </summary>
    /// <param name="lines">The content lines, each flagged as blank and carrying its source span.</param>
    /// <param name="contentIndent">
    /// The block scalar's content indentation, or <c>-1</c> when it has no content line.
    /// </param>
    private void AssembleFolded(List<BlockLine> lines, int contentIndent)
    {
        int pending = 0;
        bool any = false;
        bool prevMoreIndented = false;

        foreach (BlockLine line in lines)
        {
            if (line.Blank)
            {
                pending++;
                continue;
            }

            int contentStart = line.Start + contentIndent;
            bool moreIndented = contentStart < line.End && _source[contentStart] is (byte)' ' or (byte)'\t';
            if (any)
            {
                if (moreIndented || prevMoreIndented)
                    _store.AppendText((byte)'\n', pending + 1); // breaks adjacent to a more-indented line are all preserved
                else if (pending > 0)
                    _store.AppendText((byte)'\n', pending); // a run of blank lines preserves that many breaks, folding the join
                else
                    _store.AppendText((byte)' '); // an ordinary single line break folds to a space
            }
            else if (pending > 0)
            {
                _store.AppendText((byte)'\n', pending); // leading blank lines before the first content line
            }

            AppendBlockLine(line, contentIndent);
            pending = 0;
            any = true;
            prevMoreIndented = moreIndented;
        }

        // Re-attach trailing line breaks for chomping: one for the final content line plus any trailing blanks.
        _store.AppendText((byte)'\n', pending + (any ? 1 : 0));
    }

    /// <summary>
    /// Applies the chomping indicator to a block scalar body in the decoded text that ends with its full trailing line
    /// breaks.
    /// </summary>
    /// <param name="textStart">The decoded-text offset at which the body begins.</param>
    /// <param name="chomping">The chomping mode.</param>
    private void ApplyChomping(int textStart, YamlBlockChomping chomping)
    {
        if (chomping == YamlBlockChomping.Keep)
            return;

        byte[] text = _store.TextBuffer;
        int length = _store.TextLength;
        int trimmed = length;
        while (trimmed > textStart && text[trimmed - 1] == (byte)'\n')
            trimmed--;

        if (chomping == YamlBlockChomping.Strip || trimmed == textStart)
        {
            _store.TextLength = trimmed;
            return;
        }

        // Clip keeps the final line break of non-empty text, adding it when the text ends without one.
        if (trimmed == length)
            _store.AppendText((byte)'\n');
        else
            _store.TextLength = trimmed + 1;
    }
}
