// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutWriter.Sections.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace Bodu.Text.Toml.Writer;

internal ref partial struct TomlLayoutWriter
{
    /// <summary>
    /// Writes the document a table at a time, with each table that fits written inline among the lines of the table
    /// that holds it.
    /// </summary>
    private readonly void WriteSections()
    {
        Section[] sections = ArrayPool<Section>.Shared.Rent(64);
        int count = FindSections(ref sections);
        MeasureSections(sections.AsSpan(0, count));

        for (int i = 0; i < count; i++)
        {
            Section section = sections[i];
            if (section.InlineWidth >= 0)
                continue;

            int indent = Math.Max(0, section.Depth - 1) * _indentSize;
            if (i > 0 && _target.Length > 0)
                WriteNewLine();

            WriteLines(section.Start, section.End, indent);

            // The comments above the document would become those of the first inline table if it came directly below them.
            bool isBelowComment = i == 0 && IsOnlyComments(_text[..section.End]);
            for (int child = i + 1; child < count && sections[child].Depth > section.Depth; child++)
            {
                if (sections[child].Parent != i || sections[child].InlineWidth < 0)
                    continue;

                if (isBelowComment)
                    WriteNewLine();

                isBelowComment = false;
                _target.AppendSpaces(indent);
                WriteInlineTable(sections.AsSpan(0, count), child);
                WriteNewLine();
            }
        }

        ArrayPool<Section>.Shared.Return(sections);
    }

    /// <summary>
    /// Finds the sections of the document, the root first and each other after the one that holds it.
    /// </summary>
    /// <param name="sections">The array to fill, which is replaced by a larger one when it is full.</param>
    /// <returns>The number of sections.</returns>
    private readonly int FindSections(ref Section[] sections)
    {
        ReadOnlySpan<byte> text = _text;
        sections[0] = new Section { Parent = -1, InlineWidth = -1 };
        int count = 1;
        int block = 0;
        int position = 0;
        while (position < text.Length)
        {
            int end = TomlTextStyler.FindLineEnd(text, position, out _);
            if (end == position)
            {
                block = end + 1;
            }
            else if (text[position] == (byte)'[')
            {
                if (count == sections.Length)
                {
                    Section[] larger = ArrayPool<Section>.Shared.Rent(count * 2);
                    sections.AsSpan(0, count).CopyTo(larger);
                    ArrayPool<Section>.Shared.Return(sections);
                    sections = larger;
                }

                // The section before ends where the blank line above this one starts.
                sections[count - 1].End = Math.Max(0, block - 1);
                int depth = ReadHeader(text[position..], out _, out _);
                int parent = count - 1;
                while (sections[parent].Depth >= depth)
                    parent = sections[parent].Parent;

                sections[count++] = new Section { Start = block, Header = position, Body = end + 1, Depth = depth, Parent = parent };
            }

            position = end + 1;
        }

        sections[count - 1].End = text.Length;
        return count;
    }

    /// <summary>
    /// Finds which tables are written inline: those whose text fits on a line, and that hold nothing an inline table
    /// cannot.
    /// </summary>
    /// <param name="sections">The sections of the document.</param>
    private readonly void MeasureSections(Span<Section> sections)
    {
        // Each table is measured after those within it, whose widths it has then been given.
        for (int i = sections.Length - 1; i > 0; i--)
        {
            ref Section section = ref sections[i];
            int width = section.InlineWidth < 0 ? -1 : MeasureInline(section);
            if (width > _maxInlineTableWidth - (Math.Max(0, section.Depth - 2) * _indentSize))
                width = -1;

            // A table that fits can stand among the lines of one that does not, but a table that holds one that does not
            // keeps its section too.
            section.InlineWidth = width;
            ref Section parent = ref sections[section.Parent];
            if (width < 0)
                parent.InlineWidth = -1;
            else if (parent.InlineWidth >= 0)
                parent.InlineWidth += width + ", ".Length;
        }
    }

    /// <summary>
    /// Measures a table written inline.
    /// </summary>
    /// <param name="section">
    /// The table's section, whose <see cref="Section.InlineWidth" /> is the width of the tables within it, each with a
    /// separator.
    /// </param>
    /// <returns>
    /// The number of characters the table takes with its key, or -1 when that is more than the layout allows or the
    /// table cannot be written inline.
    /// </returns>
    private readonly int MeasureInline(Section section)
    {
        ReadOnlySpan<byte> text = _text[section.Header..section.End];

        // A character takes at most three bytes of UTF-8 for each unit it is counted as, and a header more than the key
        // and the braces.
        if (section.Start != section.Header || text[1] == (byte)'[' || text.Length > (3L * _maxInlineTableWidth) + text.IndexOf((byte)'\n'))
            return -1;

        // A comment after the header has no place on the line either.
        _ = ReadHeader(text, out int key, out int keyEnd);
        if (text[keyEnd + 1] != (byte)'\n')
            return -1;

        int width = Encoding.UTF8.GetCharCount(text[key..keyEnd]) + " = {}".Length;
        int content = section.InlineWidth;
        ReadOnlySpan<byte> body = _text[section.Body..section.End];
        while (!body.IsEmpty)
        {
            int end = TomlTextStyler.FindLineEnd(body, 0, out bool isMultiLine);
            ReadOnlySpan<byte> line = body[..end];
            if (isMultiLine || line.IsEmpty || HoldsComment(line))
                return -1;

            content += Encoding.UTF8.GetCharCount(line) + ", ".Length;
            body = body[(end + 1)..];
        }

        // The braces have a space inside them where the last value has a separator.
        return width + content;
    }

    /// <summary>
    /// Writes a table inline, with its key and the tables within it.
    /// </summary>
    /// <param name="sections">The sections of the document.</param>
    /// <param name="index">The index of the table's section.</param>
    private readonly void WriteInlineTable(ReadOnlySpan<Section> sections, int index)
    {
        Section section = sections[index];
        ReadOnlySpan<byte> header = _text[section.Header..];
        _ = ReadHeader(header, out int key, out int keyEnd);
        _target.Append(header[key..keyEnd]);
        _target.Append(" = {"u8);

        bool isEmpty = true;
        ReadOnlySpan<byte> body = _text[section.Body..section.End];
        while (!body.IsEmpty)
        {
            int end = body.IndexOf((byte)'\n');
            _target.Append(isEmpty ? " "u8 : ", "u8);
            WriteText(body[..end]);
            isEmpty = false;
            body = body[(end + 1)..];
        }

        for (int child = index + 1; child < sections.Length && sections[child].Depth > section.Depth; child++)
        {
            if (sections[child].Parent != index)
                continue;

            _target.Append(isEmpty ? " "u8 : ", "u8);
            WriteInlineTable(sections, child);
            isEmpty = false;
        }

        _target.Append(isEmpty ? "}"u8 : " }"u8);
    }

    /// <summary>
    /// Determines whether a line holds a comment.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true" /> when it does.</returns>
    private static bool HoldsComment(ReadOnlySpan<byte> line)
    {
        if (line.IndexOf((byte)'#') < 0)
            return false;

        while (true)
        {
            int start = line.IndexOfAny((byte)'"', (byte)'\'', (byte)'#');
            if (start < 0)
                return false;

            if (line[start] == (byte)'#')
                return true;

            line = line[TomlTextStyler.FindStringEnd(line, start)..];
        }
    }

    /// <summary>
    /// Determines whether the lines of the root table are comments alone.
    /// </summary>
    /// <param name="text">The lines.</param>
    /// <returns><see langword="true" /> when there is at least one, and every one is a comment.</returns>
    private static bool IsOnlyComments(ReadOnlySpan<byte> text)
    {
        if (text.IsEmpty)
            return false;

        while (!text.IsEmpty)
        {
            if (text[0] != (byte)'#')
                return false;

            text = text[(text.IndexOf((byte)'\n') + 1)..];
        }

        return true;
    }
}
