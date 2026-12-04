// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.PlainLines.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

/// <summary>
/// Reads the two lines a document of data is mostly made of, a block mapping entry <c>key: value</c> and a block
/// sequence entry <c>- value</c> whose key and value are plain scalars on one line, in one pass over the line.
/// </summary>
/// <remarks>
/// <para>
/// Each method first decides, without moving the cursor or adding a row, that the line has exactly the shape it reads:
/// the key and the value begin with an ASCII letter, digit or underscore (a value also with a sign or a decimal point
/// before a digit), one space follows the value indicator or the dash, nothing on the line can stop the scalar early or
/// begin a comment, and the line after it is indented less than the scalar's continuation lines must be. On such a line
/// the general parse adds the same row, names it with the same key through the same duplicate-key policy, and leaves
/// the cursor, the line count and the line start where these methods leave them; every other line, including every line
/// on which the general parse would report an error, is left to it.
/// </para>
/// </remarks>
internal sealed partial class YamlParser
{
    /// <summary>
    /// Reads a block mapping entry whose key and value are plain scalars on one line, when the entry at the cursor is
    /// one.
    /// </summary>
    /// <param name="mapping">The mapping row index.</param>
    /// <param name="indent">The mapping's indentation, the column of the cursor.</param>
    /// <returns>
    /// <see langword="true" /> when the entry was read, with the cursor at the line break or the end of the input that
    /// ends it; <see langword="false" /> when the entry has another shape, with nothing read.
    /// </returns>
    /// <remarks>
    /// The key ends at the first byte that can stop a simple key, which must be a value indicator, followed by one
    /// space and the value's first byte, so that the general parse stops the key at the same byte. A key longer than an
    /// implicit key may be is left to the general parse, which counts its characters.
    /// </remarks>
    private bool TryReadPlainEntry(int mapping, int indent)
    {
        int start = _pos;
        if (!IsWordByte(ByteAt(start)))
            return false;

        int colon = FindPlainLineStop(start);
        if (colon + 2 >= _length || _source[colon] != (byte)':' || _source[colon + 1] != (byte)' '
            || colon - start > YamlLimits.MaxImplicitKeyLength || !IsPlainValueStart(colon + 2))
        {
            return false;
        }

        int valueStart = colon + 2;
        int valueEnd = FindPlainValueEnd(valueStart);
        if (valueEnd < 0 || (valueEnd < _length && !EndsBeforeLessIndentedLine(valueEnd, indent + 1)))
            return false;

        int value = NewPlainScalar(valueStart, TrimmedEnd(valueStart, valueEnd), null, null);
        AddMappingChild(mapping, value, new YamlText(start, TrimmedEnd(start, colon) - start, decoded: false), start, mergeKey: false);
        _pos = valueEnd;
        return true;
    }

    /// <summary>
    /// Reads a block sequence entry whose value is a plain scalar on the dash's line, when the entry whose dash the
    /// cursor has just passed is one.
    /// </summary>
    /// <param name="sequence">The sequence row index.</param>
    /// <param name="indent">The sequence's indentation, the column of the dash.</param>
    /// <returns>
    /// <see langword="true" /> when the entry was read, with the cursor at the line break or the end of the input that
    /// ends it; <see langword="false" /> when the entry has another shape, with nothing read past the dash.
    /// </returns>
    /// <remarks>
    /// A value that holds a colon might begin a compact mapping, and one that holds a number sign might carry a
    /// comment, so the value must run to the end of its line without either.
    /// </remarks>
    private bool TryReadPlainItem(int sequence, int indent)
    {
        int valueStart = _pos + 1;
        if (ByteAt(_pos) != (byte)' ' || !IsPlainValueStart(valueStart))
            return false;

        int valueEnd = FindPlainLineStop(valueStart);
        if (valueEnd < _length && (_source[valueEnd] is (byte)':' or (byte)'#' || !EndsBeforeLessIndentedLine(valueEnd, indent + 1)))
            return false;

        int value = NewPlainScalar(valueStart, TrimmedEnd(valueStart, valueEnd), null, null);
        AppendChild(sequence, value);
        _pos = valueEnd;
        return true;
    }

    /// <summary>
    /// Finds the end of a plain value on a block mapping entry's line, as the scan of a plain scalar's line finds it,
    /// unless a comment or a value indicator stops the value first.
    /// </summary>
    /// <param name="offset">The byte offset of the value's first byte, which cannot stop it.</param>
    /// <returns>
    /// The byte offset of the line break that ends the value, or the source length; or <c>-1</c> when a comment begins
    /// on the line or a value indicator stops the value, which the general parse reads or rejects.
    /// </returns>
    /// <remarks>
    /// A number sign after white space begins a comment, and a colon before white space, a line break or the end of the
    /// input is a value indicator (production 130, <c>ns-plain-char</c>); any other number sign or colon is content.
    /// The colon at the end of the line is found where the scan stops, at the line break or the end of the input.
    /// </remarks>
    private int FindPlainValueEnd(int offset)
    {
        int stop = FindPlainLineStop(offset);
        while (stop < _length)
        {
            byte b = _source[stop];
            if (b is (byte)'\n' or (byte)'\r')
                break;

            int next = stop + 1;
            bool stopsValue = b == (byte)'#'
                ? _source[stop - 1] is (byte)' ' or (byte)'\t'
                : next < _length && _source[next] is (byte)' ' or (byte)'\t';
            if (stopsValue)
                return -1;

            stop = FindPlainLineStop(next);
        }

        // The value's first byte cannot stop it, so the byte before the stop is the value's.
        return _source[stop - 1] == (byte)':' ? -1 : stop;
    }

    /// <summary>
    /// Determines whether a value at a byte offset begins with a byte that the general parse reads as the start of a
    /// plain scalar with no node properties: an ASCII letter, digit or underscore, or a sign or decimal point followed
    /// by a digit.
    /// </summary>
    /// <param name="offset">The byte offset.</param>
    /// <returns><see langword="true" /> when a plain value begins there.</returns>
    private bool IsPlainValueStart(int offset)
    {
        byte b = ByteAt(offset);
        return IsWordByte(b) || (b is (byte)'-' or (byte)'+' or (byte)'.' && ByteAt(offset + 1) is >= (byte)'0' and <= (byte)'9');
    }

    /// <summary>
    /// Determines whether a byte is an ASCII letter, digit or underscore, none of which is a YAML indicator.
    /// </summary>
    /// <param name="b">The byte.</param>
    /// <returns><see langword="true" /> for an ASCII letter, digit or underscore.</returns>
    private static bool IsWordByte(byte b) =>
        char.IsAsciiLetterOrDigit((char)b) || b == (byte)'_';
}
