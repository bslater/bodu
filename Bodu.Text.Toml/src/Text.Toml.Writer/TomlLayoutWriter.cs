// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutWriter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Writes a finished document again in the layout a <see cref="TomlLayout" /> asks for.
/// </summary>
/// <remarks>
/// <para>
/// The input is the text the writer gives a document without a layout, whose shape <see cref="TomlTextStyler" />
/// describes, so a line can be laid out from its own text and most lines are copied as they are. Every table has a
/// header of its own, and each header follows a blank line, with the comments above it between the two.
/// </para>
/// <para>
/// Only a layout that writes tables inline needs to see more than one line at a time: whether a table fits is known
/// once its lines have been read, and the lines of an inline table go in front of the sections of the table that holds
/// it. The sections are then found first, in a pass of their own.
/// </para>
/// </remarks>
internal ref partial struct TomlLayoutWriter
{
    /// <summary>The bytes that open, close or divide a value within an array, or start a string in it.</summary>
    private static readonly SearchValues<byte> s_structure = SearchValues.Create("\"'[]{},"u8);

    /// <summary>The document as the writer gave it.</summary>
    private readonly ReadOnlySpan<byte> _text;

    /// <summary>The buffer that receives the document.</summary>
    private readonly TomlWriterBuffer _target;

    /// <summary>The number of spaces each level of tables is indented by.</summary>
    private readonly int _indentSize;

    /// <summary>The number of spaces the elements of an array are indented by when each has a line.</summary>
    private readonly int _elementIndent;

    /// <summary>The widest line an array may be written on.</summary>
    private readonly int _maxArrayWidth;

    /// <summary>The widest line a table may be written inline on.</summary>
    private readonly int _maxInlineTableWidth;

    /// <summary>Whether a string is written as a literal string when that saves its escapes.</summary>
    private readonly bool _literalStrings;

    /// <summary>Whether a string that holds a line feed is written on several lines.</summary>
    private readonly bool _multiLineStrings;

    /// <summary>Whether a line ends with a carriage return as well as a line feed.</summary>
    private readonly bool _carriageReturns;

    /// <summary>
    /// Initializes a new instance of the <see cref="TomlLayoutWriter" /> struct.
    /// </summary>
    /// <param name="text">The document as the writer gave it.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="target">The buffer that receives the document.</param>
    private TomlLayoutWriter(ReadOnlySpan<byte> text, TomlLayout layout, TomlWriterBuffer target)
    {
        _text = text;
        _target = target;
        _indentSize = layout.IndentSize;
        _elementIndent = _indentSize == 0 ? TomlCanonicalWriter.IndentSize : _indentSize;
        _maxArrayWidth = layout.MaxArrayWidth == 0 ? int.MaxValue : layout.MaxArrayWidth;
        _maxInlineTableWidth = layout.MaxInlineTableWidth;
        _literalStrings = layout.LiteralStrings;
        _multiLineStrings = layout.MultiLineStrings;
        _carriageReturns = layout.NewLine.Length == 2;
    }

    /// <summary>
    /// Writes a document in a layout.
    /// </summary>
    /// <param name="text">
    /// The document as the writer gave it. Must not be the content of <paramref name="target" />.
    /// </param>
    /// <param name="layout">The layout.</param>
    /// <param name="target">The buffer that receives the document, which must be empty.</param>
    internal static void Write(ReadOnlySpan<byte> text, TomlLayout layout, TomlWriterBuffer target)
    {
        var writer = new TomlLayoutWriter(text, layout, target);
        if (writer._maxInlineTableWidth > 0)
            writer.WriteSections();
        else
            writer.WriteLines(0, text.Length, 0);
    }

    /// <summary>
    /// Writes a run of lines.
    /// </summary>
    /// <param name="start">The index of the first line, which starts the document or follows a blank line.</param>
    /// <param name="end">The index after the last line.</param>
    /// <param name="indent">The number of spaces to indent the lines by, until one of them is a header.</param>
    private readonly void WriteLines(int start, int end, int indent)
    {
        ReadOnlySpan<byte> text = _text;
        TomlWriterBuffer target = _target;
        bool rewritesStrings = _literalStrings || _multiLineStrings;
        bool startsBlock = true;
        for (int next; start < end; start = next)
        {
            if (startsBlock)
            {
                indent = FindIndent(start, indent);
                startsBlock = false;
            }

            int lineEnd = TomlTextStyler.FindLineEnd(text, start, out bool isMultiLine);
            next = lineEnd + 1;
            ReadOnlySpan<byte> line = text[start..lineEnd];
            if (line.IsEmpty)
            {
                startsBlock = true;
                WriteNewLine();
                continue;
            }

            byte first = line[0];
            int lineIndent = indent;
            if (first is (byte)' ' or (byte)']')
            {
                // A line of an array that holds comments, which is indented already.
                int spaces = line.IndexOfAnyExcept((byte)' ');
                line = line[spaces..];
                lineIndent += spaces / TomlCanonicalWriter.IndentSize * _elementIndent;
            }

            target.AppendSpaces(lineIndent);
            if (!isMultiLine && first is not ((byte)'#' or (byte)'[')
                && (lineIndent + line.Length > _maxArrayWidth || (rewritesStrings && line.IndexOf((byte)'\\') >= 0)))
            {
                WriteLine(line, lineIndent, first is (byte)' ' or (byte)']');
            }
            else if (!_carriageReturns)
            {
                target.Append(text[(lineEnd - line.Length)..next]);
                continue;
            }
            else if (isMultiLine)
            {
                // Only the first of the string's line breaks is not a part of its value.
                int opening = line.IndexOf((byte)'\n');
                target.Append(line[..opening]);
                WriteNewLine();
                target.Append(line[(opening + 1)..]);
            }
            else
            {
                target.Append(line);
            }

            WriteNewLine();
        }
    }

    /// <summary>
    /// Gets the indentation of the lines that start a document or follow a blank line, which is that of the header they
    /// lead to when they are one, or the comments above one.
    /// </summary>
    /// <param name="start">The index of the first of the lines.</param>
    /// <param name="indent">The indentation of the lines before them.</param>
    /// <returns>The number of spaces to indent the lines by.</returns>
    private readonly int FindIndent(int start, int indent)
    {
        if (_indentSize == 0)
            return 0;

        ReadOnlySpan<byte> rest = _text[start..];
        while (!rest.IsEmpty && rest[0] == (byte)'#')
            rest = rest[(rest.IndexOf((byte)'\n') + 1)..];

        return !rest.IsEmpty && rest[0] == (byte)'['
            ? (ReadHeader(rest, out _, out _) - 1) * _indentSize
            : indent;
    }

    /// <summary>
    /// Writes a line that may hold an array too wide for it, or a string to write without its escapes.
    /// </summary>
    /// <param name="line">The line, without its indentation.</param>
    /// <param name="indent">The number of spaces written before it.</param>
    /// <param name="isElement">
    /// Whether the line belongs to an array that holds comments, and so has a value but no key.
    /// </param>
    private readonly void WriteLine(ReadOnlySpan<byte> line, int indent, bool isElement)
    {
        int start = isElement ? 0 : TomlTextStyler.FindValue(line);
        ReadOnlySpan<byte> value = line[start..];
        _target.Append(line[..start]);
        if (!isElement && value[0] == (byte)'"')
        {
            int length = TomlTextStyler.FindStringEnd(value, 0);
            WriteString(value[..length], takesLines: true);
            _target.Append(value[length..]);
            return;
        }

        // The comma after an element is a part of its line.
        if (value[0] == (byte)'[' && FindArrayEnd(value) is int end and > 2 && IsWiderThan(_maxArrayWidth - indent - (isElement ? 1 : 0), line[..(start + end)]))
        {
            WriteArray(value[..end], indent);
            value = value[end..];
        }

        WriteText(value);
    }

    /// <summary>
    /// Writes an array with one element to a line.
    /// </summary>
    /// <param name="array">The array, with its brackets, which holds at least one element.</param>
    /// <param name="indent">The indentation of the line the array starts on.</param>
    private readonly void WriteArray(ReadOnlySpan<byte> array, int indent)
    {
        _target.Append((byte)'[');
        WriteNewLine();

        int elementIndent = indent + _elementIndent;
        int start = 1;
        int depth = 0;
        int i = 1;
        while (true)
        {
            i += array[i..].IndexOfAny(s_structure);
            byte found = array[i];
            if (found is (byte)'"' or (byte)'\'')
            {
                i = TomlTextStyler.FindStringEnd(array, i);
                continue;
            }

            if (found is (byte)'[' or (byte)'{')
            {
                depth++;
            }
            else if (depth > 0)
            {
                if (found != (byte)',')
                    depth--;
            }
            else
            {
                ReadOnlySpan<byte> element = array[start..i];
                _target.AppendSpaces(elementIndent);
                if (element[0] == (byte)'[' && element.Length > 2 && IsWiderThan(_maxArrayWidth - elementIndent - 1, element))
                    WriteArray(element, elementIndent);
                else
                    WriteText(element);

                _target.Append((byte)',');
                WriteNewLine();
                if (found == (byte)']')
                    break;

                start = i + ", ".Length;
            }

            i++;
        }

        _target.AppendSpaces(indent);
        _target.Append((byte)']');
    }

    /// <summary>
    /// Writes a part of a line, with each string in it that is not a key in the form the layout asks for.
    /// </summary>
    /// <param name="text">The part, which starts outside a string.</param>
    private readonly void WriteText(ReadOnlySpan<byte> text)
    {
        if (_literalStrings)
        {
            // Only a string with an escape is rewritten, so the rest of the text is copied once none is left.
            while (text.IndexOf((byte)'\\') >= 0)
            {
                int start = text.IndexOfAny((byte)'"', (byte)'\'', (byte)'#');
                if (start < 0 || text[start] == (byte)'#')
                    break;

                int end = TomlTextStyler.FindStringEnd(text, start);
                _target.Append(text[..start]);
                if (text[start] == (byte)'"' && !text[end..].StartsWith(" = "u8))
                    WriteString(text[start..end], takesLines: false);
                else
                    _target.Append(text[start..end]);

                text = text[end..];
            }
        }

        _target.Append(text);
    }

    /// <summary>
    /// Writes a basic string that is a value in the form the layout asks for.
    /// </summary>
    /// <param name="text">The string, with its quotation marks.</param>
    /// <param name="takesLines">
    /// Whether the string is the value of a <c>key = value</c> line, and so can take more than one line.
    /// </param>
    private readonly void WriteString(ReadOnlySpan<byte> text, bool takesLines)
    {
        ReadOnlySpan<byte> content = text[1..^1];
        TomlEscapes escapes = TomlTextStyler.GetEscapes(content);
        bool multiLine = takesLines && _multiLineStrings && (escapes & (TomlEscapes.LineFeed | TomlEscapes.CarriageReturn)) == TomlEscapes.LineFeed;
        bool literal = _literalStrings && (escapes & TomlEscapes.Punctuation) != 0 && TomlTextStyler.CanBeLiteral(content, escapes, multiLine);
        if (multiLine)
            TomlTextStyler.WriteMultiLineString(_target, content, escapes, literal, _carriageReturns ? "\r\n"u8 : "\n"u8);
        else if (literal)
            TomlTextStyler.WriteLiteralString(_target, content, escapes);
        else
            _target.Append(text);
    }

    /// <summary>
    /// Ends a line.
    /// </summary>
    private readonly void WriteNewLine()
    {
        if (_carriageReturns)
            _target.Append((byte)'\r');

        _target.Append((byte)'\n');
    }

    /// <summary>
    /// Finds the end of an array.
    /// </summary>
    /// <param name="text">The text, which starts with the array's opening bracket.</param>
    /// <returns>
    /// The index after its closing bracket, or -1 when the array holds a comment and so ends on another line.
    /// </returns>
    private static int FindArrayEnd(ReadOnlySpan<byte> text)
    {
        int depth = 0;
        int i = 0;
        while (true)
        {
            int next = text[i..].IndexOfAny(s_structure);
            if (next < 0)
                return -1;

            i += next;
            byte found = text[i];
            if (found is (byte)'"' or (byte)'\'')
            {
                i = TomlTextStyler.FindStringEnd(text, i);
                continue;
            }

            i++;
            if (found is (byte)'[' or (byte)'{')
                depth++;
            else if (found != (byte)',' && --depth == 0)
                return i;
        }
    }

    /// <summary>
    /// Reads the keys of a header.
    /// </summary>
    /// <param name="header">The text, which starts with the header.</param>
    /// <param name="lastKey">When the method returns, the index of the last key.</param>
    /// <param name="end">When the method returns, the index of the bracket that follows the last key.</param>
    /// <returns>The number of keys.</returns>
    private static int ReadHeader(ReadOnlySpan<byte> header, out int lastKey, out int end)
    {
        int count = 1;
        int i = header[1] == (byte)'[' ? 2 : 1;
        lastKey = i;
        while (true)
        {
            i += header[i..].IndexOfAny((byte)'.', (byte)'"', (byte)']');
            byte found = header[i];
            if (found == (byte)']')
            {
                end = i;
                return count;
            }

            if (found == (byte)'"')
            {
                i = TomlTextStyler.FindStringEnd(header, i);
                continue;
            }

            count++;
            lastKey = ++i;
        }
    }

    /// <summary>
    /// Determines whether text takes more than a number of characters.
    /// </summary>
    /// <param name="width">The number of characters.</param>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true" /> when it does.</returns>
    private static bool IsWiderThan(int width, ReadOnlySpan<byte> text) =>
        text.Length > width && Encoding.UTF8.GetCharCount(text) > width;
}
