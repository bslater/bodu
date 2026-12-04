// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockQuoted.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Reads the quoted scalars of a document in the simple block form: finds where each closes on its line, and reads it
/// through the general parse's own decoding and row making, so that its text, its decoded bytes and its row are the
/// general parse's.
/// </summary>
/// <remarks>
/// <para>
/// A line holds a quoted scalar in the form only when the scalar closes on that line and the general parse's decoding
/// accepts each of its escapes, so that <see cref="ReadDoubleQuoted" /> and <see cref="ReadSingleQuoted" />, called
/// from its opening quote, read it to its closing quote without reading a line break and without throwing. The scan
/// that decides it accepts an escape exactly when <see cref="ReadEscape" /> does; any other scalar is left to the
/// general parse, which decodes, folds or rejects it from the document's start.
/// </para>
/// <para>
/// The scalars are decoded in the order the general parse decodes them, a line's key before its value and each line
/// before the next, into the store's decoded text, so that every decoded span starts where the general parse starts it.
/// A document the reading declines after it decoded a scalar has its decoded text emptied with its rows.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>
    /// Finds the end of a quoted scalar that begins at a byte offset, when it closes on its line, as the general
    /// parse's decoding of it finds the end: a single-quoted scalar at the first apostrophe that no second one follows,
    /// and a double-quoted scalar at the first quotation mark that no escape holds, when the decoding accepts each
    /// escape.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="quote">The byte offset of the opening quote, an apostrophe or a quotation mark.</param>
    /// <returns>
    /// The byte offset just past the closing quote; or <c>-1</c> when a line feed or the end of the input comes first,
    /// or an escape is one the decoding rejects.
    /// </returns>
    private static int FindSimpleQuoteEnd(ReadOnlySpan<byte> source, int quote)
    {
        int length = source.Length;
        int p = quote + 1;
        if (source[quote] == (byte)'\'')
        {
            while (true)
            {
                int stop = source[p..].IndexOfAny((byte)'\'', (byte)'\n');
                if (stop < 0 || source[p + stop] == (byte)'\n')
                    return -1;

                // Two apostrophes stand for one, as the decoding reads them.
                p += stop + 1;
                if (p == length || source[p] != (byte)'\'')
                    return p;

                p++;
            }
        }

        while (true)
        {
            int stop = source[p..].IndexOfAny((byte)'"', (byte)'\\', (byte)'\n');
            if (stop < 0)
                return -1;

            p += stop;
            byte b = source[p];
            if (b == (byte)'"')
                return p + 1;

            int width = b == (byte)'\\' ? SimpleEscapeWidth(source, p + 1) : -1;
            if (width < 0)
                return -1;

            p += 1 + width;
        }
    }

    /// <summary>
    /// Returns the number of bytes after a backslash that an escape takes, when <see cref="ReadEscape" /> accepts it.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="at">The byte offset just past the backslash.</param>
    /// <returns>The escape's length less its backslash; or <c>-1</c> when the decoding rejects the escape.</returns>
    /// <remarks>
    /// An escape of eight hexadecimal digits is read as <see cref="ReadHex" /> reads it, into a 32-bit integer, so that
    /// a value past <c>7FFFFFFF</c> is the negative integer the decoding rejects, as it rejects every value that is not
    /// a Unicode scalar value. A high surrogate must be followed directly by the escape of a low surrogate, as
    /// <see cref="ReadUtf16Escape" /> requires.
    /// </remarks>
    private static int SimpleEscapeWidth(ReadOnlySpan<byte> source, int at)
    {
        if (at >= source.Length)
            return -1;

        switch (source[at])
        {
            case (byte)'0' or (byte)'a' or (byte)'b' or (byte)'t' or (byte)'\t' or (byte)'n' or (byte)'v' or (byte)'f' or (byte)'r'
                or (byte)'e' or (byte)' ' or (byte)'"' or (byte)'/' or (byte)'\\' or (byte)'N' or (byte)'_' or (byte)'L' or (byte)'P':
                return 1;

            case (byte)'x':
                return TryReadSimpleHex(source, at + 1, 2, out _) ? 3 : -1;

            case (byte)'U':
                return TryReadSimpleHex(source, at + 1, 8, out int codePoint) && IsValidSimpleEscapeCodePoint(codePoint) ? 9 : -1;

            case (byte)'u':
                if (!TryReadSimpleHex(source, at + 1, 4, out int unit))
                    return -1;

                if (unit is < 0xD800 or > 0xDBFF)
                    return IsValidSimpleEscapeCodePoint(unit) ? 5 : -1;

                int low = at + 5;
                return low + 1 < source.Length && source[low] == (byte)'\\' && source[low + 1] == (byte)'u'
                    && TryReadSimpleHex(source, low + 2, 4, out int lowUnit) && lowUnit is >= 0xDC00 and <= 0xDFFF
                    ? 11
                    : -1;

            default:
                return -1;
        }
    }

    /// <summary>
    /// Reads a number of hexadecimal digits as <see cref="ReadHex" /> reads them, into a 32-bit integer.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="at">The byte offset of the first digit.</param>
    /// <param name="count">The number of digits.</param>
    /// <param name="value">When the method returns <see langword="true" />, the value the digits spell.</param>
    /// <returns><see langword="true" /> when every digit is there and hexadecimal.</returns>
    private static bool TryReadSimpleHex(ReadOnlySpan<byte> source, int at, int count, out int value)
    {
        value = 0;
        for (int i = 0; i < count; i++)
        {
            if (at + i >= source.Length)
                return false;

            byte b = source[at + i];
            int digit = b switch
            {
                >= (byte)'0' and <= (byte)'9' => b - (byte)'0',
                >= (byte)'a' and <= (byte)'f' => b - (byte)'a' + 10,
                >= (byte)'A' and <= (byte)'F' => b - (byte)'A' + 10,
                _ => -1,
            };

            if (digit < 0)
                return false;

            value = (value << 4) | digit;
        }

        return true;
    }

    /// <summary>
    /// Determines whether <see cref="ValidateEscapeCodePoint" /> accepts the code point an escape spells.
    /// </summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>
    /// <see langword="true" /> when the code point is a Unicode scalar value: not negative, not a surrogate, and at
    /// most <c>U+10FFFF</c>.
    /// </returns>
    private static bool IsValidSimpleEscapeCodePoint(int codePoint) =>
        Rune.IsValid(codePoint);

    /// <summary>
    /// Decodes a quoted key through the general parse's decoding and adds it to an open mapping unless the mapping
    /// already holds it.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="frame">The mapping.</param>
    /// <param name="level">The mapping's nesting depth less one.</param>
    /// <param name="quote">The byte offset of the key's opening quote, from which the key closes on its line.</param>
    /// <param name="key">When the method returns, the key's text, in the source or in the store's decoded text.</param>
    /// <returns>
    /// <see langword="true" /> when the key was added; <see langword="false" /> when the mapping already holds it, or
    /// when the reading has compared more colliding keys than it allows.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool AddSimpleQuotedKey(ReadOnlySpan<byte> source, ref SimpleBlockFrame frame, int level, int quote, out YamlText key)
    {
        // The key closes on its line, so the decoding reads no line break; as for every implicit key, the general parse
        // passes no continuation indentation.
        _pos = quote;
        key = source[quote] == (byte)'"' ? ReadDoubleQuoted(-1) : ReadSingleQuoted(-1);
        return key.Decoded
            ? AddSimpleKey(source, _store.TextBuffer.AsSpan(0, _store.TextLength), ref frame, level, key.Start, key.Length, decoded: true)
            : AddSimpleKey(source, source, ref frame, level, key.Start, key.Length, decoded: false);
    }

    /// <summary>
    /// Adds the row of a value that is not a plain scalar to an open container: a quoted scalar, read through the
    /// general parse's decoding and row making, or an empty flow collection, which counts toward the nesting depth as
    /// <see cref="ParseFlowSequence" /> and <see cref="ParseFlowMapping" /> count it.
    /// </summary>
    /// <param name="source">The document's source.</param>
    /// <param name="frame">The container that holds the value.</param>
    /// <param name="start">The byte offset of the value's opening quote, bracket or brace.</param>
    /// <param name="depth">The container's nesting depth.</param>
    /// <param name="key">The key that names the value, or a key of length <c>-1</c> for an item.</param>
    /// <returns>
    /// <see langword="true" /> when the row was added; <see langword="false" /> when an empty flow collection would
    /// nest deeper than the maximum depth.
    /// </returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool AddSimpleSpecialValue(ReadOnlySpan<byte> source, ref SimpleBlockFrame frame, int start, int depth, YamlText key)
    {
        byte opener = source[start];
        int row;
        if (opener is (byte)'[' or (byte)'{')
        {
            // An empty flow collection is the container NewContainer makes, with no child.
            if (depth + 1 > _maxDepth)
                return false;

            row = NewSimpleRow();
            _simpleRows[row].SetContainer(opener == (byte)'[' ? YamlReaderNodeKind.Sequence : YamlReaderNodeKind.Mapping, start, key.Start, key.Length);
            MarkSimpleKeyDecoded(ref _simpleRows[row], key);
            AppendSimpleChild(ref frame, row);
            return true;
        }

        // The scalar closes on its line, so no continuation indentation is read. The general parse makes the row with
        // the store's row count in step with the rows written so far, and may move them to a larger buffer.
        bool doubleQuoted = opener == (byte)'"';
        _pos = start;
        YamlText text = doubleQuoted ? ReadDoubleQuoted(-1) : ReadSingleQuoted(-1);
        _store.SetRowCount(_simpleRowCount);
        row = NewText(text, doubleQuoted ? YamlScalarStyle.DoubleQuoted : YamlScalarStyle.SingleQuoted, start, null, null);
        _simpleRows = _store.Rows;
        _simpleRowCount = row + 1;
        if (key.Length >= 0)
            _simpleRows[row].SetKey(key);

        AppendSimpleChild(ref frame, row);
        return true;
    }
}
