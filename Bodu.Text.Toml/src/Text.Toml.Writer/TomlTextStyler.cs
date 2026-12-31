// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTextStyler.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Rewrites values in the text the writer has given in another of the forms TOML has for them: a basic string as a
/// literal or a multi-line one, and a decimal integer in another base.
/// </summary>
/// <remarks>
/// <para>
/// The input is always text this package wrote, never a document it was given, and that text has a regular shape: a key
/// is bare or a basic string and is followed by <c>" = "</c>; a line feed ends a line, except inside a multi-line
/// string; a line that starts with a bracket is a header, one that starts with a space or a closing bracket is a line
/// of an array that holds comments; and outside a string and a comment there is no quotation mark, apostrophe or number
/// sign.
/// </para>
/// <para>
/// Every member leaves a value that is already in another form as it is, so a style asked for closest to a value is the
/// one it keeps.
/// </para>
/// </remarks>
internal static class TomlTextStyler
{
    /// <summary>The bytes that end a basic string or start an escape in it.</summary>
    private static readonly SearchValues<byte> s_quoteOrEscape = SearchValues.Create("\"\\"u8);

    /// <summary>The most bytes <see cref="FormatInteger" /> writes: a prefix, and a binary digit for each bit but the sign.</summary>
    internal const int MaxIntegerLength = 65;

    /// <summary>The bytes that end a bare value or key.</summary>
    private static readonly SearchValues<byte> s_tokenEnd = SearchValues.Create(" ,]}"u8);

    /// <summary>
    /// Finds the end of a one-line string.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the string's opening delimiter.</param>
    /// <returns>The index after its closing delimiter.</returns>
    internal static int FindStringEnd(ReadOnlySpan<byte> text, int start)
    {
        int i = start + 1;
        if (text[start] == (byte)'\'')
            return i + text[i..].IndexOf((byte)'\'') + 1;

        while (true)
        {
            i += text[i..].IndexOfAny(s_quoteOrEscape);
            if (text[i] == (byte)'"')
                return i + 1;

            i += 2;
        }
    }

    /// <summary>
    /// Finds the value of a line that starts with a key.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The index of the value's first byte.</returns>
    internal static int FindValue(ReadOnlySpan<byte> line) =>
        (line[0] == (byte)'"' ? FindStringEnd(line, 0) : line.IndexOf((byte)' ')) + " = ".Length;

    /// <summary>
    /// Finds the end of a line, which is not the first line feed after its start when its value is a multi-line string.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the line's first byte.</param>
    /// <param name="isMultiLine">When the method returns, whether the line's value is a multi-line string.</param>
    /// <returns>The index of the line feed that ends the line.</returns>
    internal static int FindLineEnd(ReadOnlySpan<byte> text, int start, out bool isMultiLine)
    {
        ReadOnlySpan<byte> rest = text[start..];
        int length = rest.IndexOf((byte)'\n');
        Debug.Assert(length >= 0, "The writer ends every line.");

        // Only the opening of a multi-line string puts a group of three quotes at the end of a line. A comment can end
        // the same way, so the line is read from its key when it seems to have one.
        isMultiLine = length > 6
            && rest[length - 1] is (byte)'"' or (byte)'\''
            && rest[length - 2] == rest[length - 1]
            && rest[length - 3] == rest[length - 1]
            && rest[length - 4] == (byte)' '
            && rest[0] is not ((byte)'#' or (byte)' ' or (byte)'[' or (byte)']')
            && FindValue(rest) == length - 3;
        return start + (isMultiLine ? FindMultiLineEnd(rest, length + 1, rest[length - 1]) : length);
    }

    /// <summary>
    /// Gets the kinds of escape a basic string has.
    /// </summary>
    /// <param name="content">The text between the string's quotation marks.</param>
    /// <returns>The kinds of escape found.</returns>
    internal static TomlEscapes GetEscapes(ReadOnlySpan<byte> content)
    {
        TomlEscapes escapes = TomlEscapes.None;
        int i;
        while ((i = content.IndexOf((byte)'\\')) >= 0)
        {
            escapes |= content[i + 1] switch
            {
                (byte)'\\' or (byte)'"' => TomlEscapes.Punctuation,
                (byte)'n' => TomlEscapes.LineFeed,
                (byte)'t' => TomlEscapes.Tab,
                (byte)'r' => TomlEscapes.CarriageReturn,
                _ => TomlEscapes.Control,
            };
            content = content[(i + 2)..];
        }

        return escapes;
    }

    /// <summary>
    /// Writes a basic string in the form a style asks for, or as it is when that form cannot hold it.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="text">
    /// The string, with its quotation marks. Must not be a part of <paramref name="target" />.
    /// </param>
    /// <param name="style">The style.</param>
    /// <param name="takesLines">
    /// Whether the string is the value of a <c>key = value</c> line, and so can take more than one line.
    /// </param>
    /// <returns>
    /// <see langword="true" /> when the string was written in another form; <see langword="false" /> when it was
    /// written as it is.
    /// </returns>
    internal static bool WriteString(TomlWriterBuffer target, ReadOnlySpan<byte> text, TomlStringStyle style, bool takesLines)
    {
        ReadOnlySpan<byte> content = text[1..^1];
        TomlEscapes escapes = GetEscapes(content);
        bool multiLine = takesLines && style is (TomlStringStyle.MultiLine or TomlStringStyle.MultiLineLiteral) && (escapes & TomlEscapes.CarriageReturn) == 0;
        bool literal = style is (TomlStringStyle.Literal or TomlStringStyle.MultiLineLiteral) && CanBeLiteral(content, escapes, multiLine);
        if (multiLine)
            WriteMultiLineString(target, content, escapes, literal, "\n"u8);
        else if (literal)
            WriteLiteralString(target, content, escapes);
        else
            target.Append(text);

        return multiLine || literal;
    }

    /// <summary>
    /// Determines whether a literal string can hold a basic string's value.
    /// </summary>
    /// <param name="content">The text between the string's quotation marks.</param>
    /// <param name="escapes">The kinds of escape it has.</param>
    /// <param name="multiLine">Whether the literal string is a multi-line one.</param>
    /// <returns><see langword="true" /> when it can.</returns>
    internal static bool CanBeLiteral(ReadOnlySpan<byte> content, TomlEscapes escapes, bool multiLine)
    {
        TomlEscapes held = TomlEscapes.Punctuation | TomlEscapes.Tab | (multiLine ? TomlEscapes.LineFeed : TomlEscapes.None);
        if ((escapes & ~held) != 0)
            return false;

        return multiLine
            ? content.IndexOf("'''"u8) < 0 && (content.IsEmpty || content[^1] != (byte)'\'')
            : content.IndexOf((byte)'\'') < 0;
    }

    /// <summary>
    /// Writes a basic string's value as a literal string, which must be able to hold it.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="content">The text between the basic string's quotation marks.</param>
    /// <param name="escapes">The kinds of escape it has.</param>
    internal static void WriteLiteralString(TomlWriterBuffer target, ReadOnlySpan<byte> content, TomlEscapes escapes)
    {
        target.Append((byte)'\'');
        WriteUnescaped(target, content, escapes);
        target.Append((byte)'\'');
    }

    /// <summary>
    /// Writes a basic string's value as a multi-line string. The line break TOML drops after the opening delimiter
    /// starts the value on a line of its own.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="content">The text between the basic string's quotation marks.</param>
    /// <param name="escapes">The kinds of escape it has.</param>
    /// <param name="literal">
    /// Whether to write a literal string, which must be able to hold the value, rather than a basic one.
    /// </param>
    /// <param name="newLine">The line break after the opening delimiter, which is not a part of the value.</param>
    internal static void WriteMultiLineString(TomlWriterBuffer target, ReadOnlySpan<byte> content, TomlEscapes escapes, bool literal, ReadOnlySpan<byte> newLine)
    {
        target.Append(literal ? "'''"u8 : "\"\"\""u8);
        target.Append(newLine);
        if (literal)
            WriteUnescaped(target, content, escapes);
        else
            WriteMultiLineContent(target, content);

        target.Append(literal ? "'''"u8 : "\"\"\""u8);
    }

    /// <summary>
    /// Writes an integer in the specified base.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="value">The integer.</param>
    /// <param name="format">The base; a negative integer is written in decimal whatever it is.</param>
    internal static void WriteInteger(TomlWriterBuffer target, long value, TomlIntegerFormat format) =>
        target.Advance(FormatInteger(target.Reserve(MaxIntegerLength), value, format));

    /// <summary>
    /// Formats an integer in the specified base.
    /// </summary>
    /// <param name="destination">The span to write to, of at least <see cref="MaxIntegerLength" /> bytes.</param>
    /// <param name="value">The integer.</param>
    /// <param name="format">The base; a negative integer is written in decimal whatever it is.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int FormatInteger(Span<byte> destination, long value, TomlIntegerFormat format)
    {
        if (format == TomlIntegerFormat.Decimal || value < 0)
            return TomlTextEncoder.FormatInteger(destination, value);

        (int bits, byte prefix) = format switch
        {
            TomlIntegerFormat.Hexadecimal => (4, (byte)'x'),
            TomlIntegerFormat.Octal => (3, (byte)'o'),
            _ => (1, (byte)'b'),
        };

        int digits = 1;
        for (long rest = value >> bits; rest != 0; rest >>= bits)
            digits++;

        Span<byte> span = destination[..(digits + 2)];
        span[0] = (byte)'0';
        span[1] = prefix;
        for (int i = span.Length - 1; i > 1; i--, value >>= bits)
            span[i] = "0123456789ABCDEF"u8[(int)(value & ((1L << bits) - 1))];

        return span.Length;
    }

    /// <summary>
    /// Writes whole lines, with the value of each, and everything in it, in the forms two styles ask for.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="text">The lines. Must not be a part of <paramref name="target" />.</param>
    /// <param name="integerFormat">The base of the integers.</param>
    /// <param name="stringStyle">The form of the strings.</param>
    internal static void WriteLines(TomlWriterBuffer target, ReadOnlySpan<byte> text, TomlIntegerFormat integerFormat, TomlStringStyle stringStyle)
    {
        while (!text.IsEmpty)
        {
            int end = FindLineEnd(text, 0, out bool isMultiLine);
            ReadOnlySpan<byte> line = text[..end];
            if (line.IsEmpty || isMultiLine || line[0] is (byte)'#' or (byte)'[')
            {
                target.Append(line);
            }
            else if (line[0] is (byte)' ' or (byte)']')
            {
                WriteValues(target, line, integerFormat, stringStyle);
            }
            else
            {
                int value = FindValue(line);
                target.Append(line[..value]);
                line = line[value..];
                if (line[0] == (byte)'"')
                {
                    int length = FindStringEnd(line, 0);
                    WriteString(target, line[..length], stringStyle, takesLines: true);
                    target.Append(line[length..]);
                }
                else
                {
                    WriteValues(target, line, integerFormat, stringStyle);
                }
            }

            target.Append((byte)'\n');
            text = text[(end + 1)..];
        }
    }

    /// <summary>
    /// Writes a part of one line, with each value in it in the form a style asks for and each key as it is.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="text">
    /// The part, which starts outside a string. Must not be a part of <paramref name="target" />.
    /// </param>
    /// <param name="integerFormat">The base of the integers.</param>
    /// <param name="stringStyle">The form of the strings.</param>
    internal static void WriteValues(TomlWriterBuffer target, ReadOnlySpan<byte> text, TomlIntegerFormat integerFormat, TomlStringStyle stringStyle)
    {
        int i = 0;
        while (i < text.Length)
        {
            byte first = text[i];
            if (first is (byte)' ' or (byte)',' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'=')
            {
                target.Append(first);
                i++;
                continue;
            }

            if (first == (byte)'#')
                break;

            int end;
            if (first is (byte)'"' or (byte)'\'')
            {
                end = FindStringEnd(text, i);
            }
            else
            {
                int length = text[i..].IndexOfAny(s_tokenEnd);
                end = length < 0 ? text.Length : i + length;
            }

            ReadOnlySpan<byte> token = text[i..end];
            if (text[end..].StartsWith(" = "u8))
                target.Append(token);
            else if (first == (byte)'"')
                WriteString(target, token, stringStyle, takesLines: false);
            else if (integerFormat != TomlIntegerFormat.Decimal && TryReadInteger(token, out long value))
                WriteInteger(target, value, integerFormat);
            else
                target.Append(token);

            i = end;
        }

        target.Append(text[i..]);
    }

    /// <summary>
    /// Reads a token as a decimal integer.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="value">When the method returns <see langword="true" />, the integer.</param>
    /// <returns><see langword="true" /> when the whole token is one.</returns>
    private static bool TryReadInteger(ReadOnlySpan<byte> token, out long value) =>
        Utf8Parser.TryParse(token, out value, out int consumed) && consumed == token.Length;

    /// <summary>
    /// Finds the end of a line whose value is a multi-line string.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the string's content.</param>
    /// <param name="quote">The byte its delimiters are made of.</param>
    /// <returns>The index of the line feed after its closing delimiter.</returns>
    private static int FindMultiLineEnd(ReadOnlySpan<byte> text, int start, byte quote)
    {
        int i = start;
        if (quote == (byte)'\'')
        {
            i += text[i..].IndexOf("'''"u8) + 3;
        }
        else
        {
            while (true)
            {
                i += text[i..].IndexOfAny(s_quoteOrEscape);
                if (text[i] == (byte)'\\')
                {
                    i += 2;
                    continue;
                }

                if (text[i + 1] == (byte)'"')
                    break;

                i++;
            }

            // The writer never leaves two quotation marks together in the content.
            i += 3;
        }

        return i + text[i..].IndexOf((byte)'\n');
    }

    /// <summary>
    /// Writes a basic string's value without its escapes, which must be of a backslash, a quotation mark, a tab or a
    /// line feed.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="content">The text between the basic string's quotation marks.</param>
    /// <param name="escapes">The kinds of escape it has.</param>
    private static void WriteUnescaped(TomlWriterBuffer target, ReadOnlySpan<byte> content, TomlEscapes escapes)
    {
        if (escapes != TomlEscapes.None)
        {
            int i;
            while ((i = content.IndexOf((byte)'\\')) >= 0)
            {
                target.Append(content[..i]);
                target.Append(content[i + 1] switch
                {
                    (byte)'n' => (byte)'\n',
                    (byte)'t' => (byte)'\t',
                    byte other => other,
                });
                content = content[(i + 2)..];
            }
        }

        target.Append(content);
    }

    /// <summary>
    /// Writes a basic string's value as the content of a multi-line basic string: its line feeds as they are, its
    /// quotation marks without an escape where none is needed, and its other escapes unchanged.
    /// </summary>
    /// <param name="target">The buffer to write to.</param>
    /// <param name="content">The text between the basic string's quotation marks.</param>
    private static void WriteMultiLineContent(TomlWriterBuffer target, ReadOnlySpan<byte> content)
    {
        // A quotation mark after another, or at the end, keeps its escape, so that no two stand together and nothing in the
        // content can be read as a part of the closing delimiter.
        bool afterQuote = false;
        int i;
        while ((i = content.IndexOf((byte)'\\')) >= 0)
        {
            target.Append(content[..i]);
            afterQuote &= i == 0;

            byte escaped = content[i + 1];
            content = content[(i + 2)..];
            if (escaped == (byte)'n')
            {
                target.Append((byte)'\n');
                afterQuote = false;
            }
            else if (escaped == (byte)'"' && !afterQuote && !content.IsEmpty)
            {
                target.Append((byte)'"');
                afterQuote = true;
            }
            else
            {
                target.Append((byte)'\\');
                target.Append(escaped);
                afterQuote = escaped == (byte)'"';
            }
        }

        target.Append(content);
    }
}
