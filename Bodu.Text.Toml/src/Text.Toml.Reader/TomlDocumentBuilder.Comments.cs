// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilder.Comments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bodu.Text.Toml.Reader;

// Assigns the comments of a document to the rows they belong to, when a build is asked to record them.
//
// A comment at the end of a line belongs to the value or header the line ends with, which is known when the comment is
// read. Comments on lines of their own belong to what follows them, so they wait: each loop that reads values holds the
// index of the first comment that waits in it, and assigns the group once the next value has its row, or its container
// closes. A value's own comments are recorded, and assigned, between the two, so a group ends at the first comment that
// already has its row.
//
// None of this is inlined into the loops that read a document, which test one local for a comment that waits.
internal sealed partial class TomlDocumentBuilder
{
    /// <summary>The key segments of the header of the section being read; empty for the root's own keys. Kept only while comments are recorded.</summary>
    private readonly List<KeySegment> _header = [];

    /// <summary>The rows on the path of a section, the root's aside, down to its table, found only once comments wait at its end. An array of tables on the path stands before the element of it the path leads into.</summary>
    private readonly List<int> _section = [];

    /// <summary>The rows on the path of the section a header starts, while it is compared with <see cref="_section" />.</summary>
    private readonly List<int> _nextSection = [];

    /// <summary>The comments of the last build in source order; <see langword="null" /> when it did not record them.</summary>
    private List<TomlCommentSpan>? _comments;

    /// <summary>
    /// Gets the comments of the last build.
    /// </summary>
    /// <value>
    /// The comments in source order, each with its row, or <see langword="null" /> when the build did not record them.
    /// </value>
    internal List<TomlCommentSpan>? Comments => _comments;

    /// <summary>
    /// Determines whether a comment is the first thing on its line, a comma or the bracket that opens its container
    /// aside.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="hash">The offset of the comment's <c>#</c>.</param>
    /// <returns><see langword="true" /> when no value or header ends on the line before the comment.</returns>
    private static bool IsOnOwnLine(ReadOnlySpan<byte> source, int hash)
    {
        int last = source[..hash].LastIndexOfAnyExcept(" \t,"u8);
        return last < 0 || source[last] is (byte)'\n' or (byte)'[' or (byte)'{';
    }

    /// <summary>
    /// Determines whether the line before a comment on a line of its own is blank.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="comment">The comment.</param>
    /// <returns><see langword="true" /> when a blank line, or one of white space, stands above the comment.</returns>
    private static bool IsAfterBlankLine(ReadOnlySpan<byte> source, TomlCommentSpan comment)
    {
        ReadOnlySpan<byte> before = source[..(comment.Start - 1)];
        return before[(before.LastIndexOfAnyExcept(" \t\r\n"u8) + 1)..].Count((byte)'\n') > 1;
    }

    /// <summary>
    /// Determines whether the line after a comment is blank, or the document ends with the comment's line.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="comment">The comment.</param>
    /// <returns><see langword="true" /> when nothing stands directly below the comment.</returns>
    private static bool IsBeforeBlankLine(ReadOnlySpan<byte> source, TomlCommentSpan comment)
    {
        ReadOnlySpan<byte> after = source[(comment.Start + comment.Length)..];
        int next = after.IndexOfAnyExcept(" \t\r\n"u8);
        return next < 0 || after[..next].Count((byte)'\n') > 1;
    }

    /// <summary>
    /// Records the comment the lexer is on, assigning it at once when it ends the line of a value or header.
    /// </summary>
    /// <param name="lexer">The lexer, positioned on the comment.</param>
    /// <param name="previous">
    /// The row of the value or header read last by the loop the comment is in, or a negative number when there is none.
    /// </param>
    /// <param name="waiting">
    /// The index of the first comment that waits in the loop, or <c>-1</c>; set when the comment is the first to wait.
    /// </param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RecordComment(ref Utf8TomlReader lexer, int previous, ref int waiting)
    {
        List<TomlCommentSpan> comments = _comments!;
        if (previous >= 0 && !IsOnOwnLine(lexer.Source, lexer.ValueStart - 1))
        {
            comments.Add(new TomlCommentSpan(previous, TomlCommentPlace.Inline, lexer.ValueStart, lexer.ValueLength));
            AddFlag(previous, TomlReaderRowFlags.Commented);
            return;
        }

        if (waiting < 0)
            waiting = comments.Count;

        comments.Add(new TomlCommentSpan(-1, TomlCommentPlace.Leading, lexer.ValueStart, lexer.ValueLength));
    }

    /// <summary>
    /// Assigns the comments that wait to a row.
    /// </summary>
    /// <param name="waiting">The index of the first comment that waits; set to <c>-1</c>.</param>
    /// <param name="row">The row.</param>
    /// <param name="place">Where the comments stand relative to the row's value.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AssignComments(ref int waiting, int row, TomlCommentPlace place)
    {
        AssignComments(waiting, FindEndOfWaiting(waiting), row, place);
        waiting = -1;
    }

    /// <summary>
    /// Assigns the comments that wait above a key on a line of the document's own.
    /// </summary>
    /// <param name="waiting">The index of the first comment that waits; set to <c>-1</c>.</param>
    /// <param name="isFirst">Whether the key is the first thing in the document but for the comments.</param>
    /// <param name="value">The row of the key's value.</param>
    /// <param name="source">The source.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AssignMemberComments(ref int waiting, bool isFirst, int value, ReadOnlySpan<byte> source)
    {
        int start = isFirst ? AssignTopComments(waiting, source) : waiting;
        AssignComments(start, FindEndOfWaiting(start), value, TomlCommentPlace.Leading);
        waiting = -1;
    }

    /// <summary>
    /// Finds the rows on the path of the section being read, for the comments that wait at its end.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <remarks>
    /// The path of an array of tables leads into its last element, so the rows are found before a header that ends the
    /// section adds another.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FindSection(ReadOnlySpan<byte> source) =>
        FindPath(CollectionsMarshal.AsSpan(_header), _section, source);

    /// <summary>
    /// Finds the rows on the path a header's keys name.
    /// </summary>
    /// <param name="keys">The key segments of the header, whose section has been defined.</param>
    /// <param name="rows">The list that receives the rows, which is cleared first.</param>
    /// <param name="source">The source.</param>
    private void FindPath(ReadOnlySpan<KeySegment> keys, List<int> rows, ReadOnlySpan<byte> source)
    {
        rows.Clear();
        int row = 0;
        foreach (KeySegment key in keys)
        {
            row = FindChild(row, key, source);
            rows.Add(row);
            if (_rows[row].Kind == TomlReaderNodeKind.Array)
            {
                row = _rows[row].LastChild;
                rows.Add(row);
            }
        }
    }

    /// <summary>
    /// Assigns the comments that wait when a header starts a section, and keeps the header's keys.
    /// </summary>
    /// <param name="path">The index in the segment stack of the header's first key segment.</param>
    /// <param name="waiting">The index of the first comment that waits, or <c>-1</c>; set to <c>-1</c>.</param>
    /// <param name="previous">
    /// The row of the value or header read last before the comments, or <c>-1</c> when nothing was.
    /// </param>
    /// <param name="source">The source.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EnterSection(int path, ref int waiting, int previous, ReadOnlySpan<byte> source)
    {
        ReadOnlySpan<KeySegment> keys = _segments.AsSpan(path, _segmentCount - path);
        if (waiting >= 0)
        {
            int start;
            if (previous < 0)
            {
                start = AssignTopComments(waiting, source);
            }
            else
            {
                FindPath(keys, _nextSection, source);
                start = AssignEndingComments(waiting, _comments!.Count, CountShared(_section, _nextSection), source);
            }

            AssignComments(start, _comments!.Count, _current, TomlCommentPlace.Leading);
            waiting = -1;
        }

        _header.Clear();
        _header.AddRange(keys);
    }

    /// <summary>
    /// Assigns the comments that wait when the document ends.
    /// </summary>
    /// <param name="waiting">The index of the first comment that waits.</param>
    /// <param name="isFirst">Whether the document holds nothing but the comments.</param>
    /// <param name="source">The source.</param>
    /// <remarks>
    /// The last group of comments ends the root table, unless it is directly below the last line of a section.
    /// </remarks>
    private void AssignLastComments(int waiting, bool isFirst, ReadOnlySpan<byte> source)
    {
        int end = _comments!.Count;
        if (isFirst)
        {
            AssignComments(waiting, end, 0, TomlCommentPlace.Leading);
            return;
        }

        FindSection(source);
        int last = end - 1;
        while (last > waiting && !IsBeforeBlankLine(source, _comments[last - 1]))
            last--;

        // The last group can only be directly below a line when it is also the first.
        int start = AssignEndingComments(waiting, last > waiting ? last : end, 0, source, isLast: last == waiting);
        AssignComments(start, end, 0, TomlCommentPlace.Trailing);
    }

    /// <summary>
    /// Assigns the comments at the top of the document, down to the last of them with a blank line below it, to the
    /// root table.
    /// </summary>
    /// <param name="start">The index of the first comment.</param>
    /// <param name="source">The source.</param>
    /// <returns>The index of the first comment left.</returns>
    private int AssignTopComments(int start, ReadOnlySpan<byte> source)
    {
        int end = FindEndOfWaiting(start);
        while (end > start && !IsBeforeBlankLine(source, _comments![end - 1]))
            end--;

        AssignComments(start, end, 0, TomlCommentPlace.Leading);
        return end;
    }

    /// <summary>
    /// Assigns the groups of comments below a section, each with a blank line below it, to the tables and arrays that
    /// end there.
    /// </summary>
    /// <param name="start">The index of the first comment.</param>
    /// <param name="end">The index after the last comment to assign.</param>
    /// <param name="shared">The number of rows on the section's path that the next section's path shares.</param>
    /// <param name="source">The source.</param>
    /// <param name="isLast">Whether only a group directly below the section's last line can be assigned.</param>
    /// <returns>The index of the first comment left.</returns>
    /// <remarks>
    /// A group directly below the section's last line is at the end of the section's table. A group apart from it is at
    /// the end of a table or array written as sections, the last of which is this one, since that is where a writer
    /// puts the comments that end such a table or array. When several of them end here, each group takes the next one
    /// out.
    /// </remarks>
    private int AssignEndingComments(int start, int end, int shared, ReadOnlySpan<byte> source, bool isLast = false)
    {
        int level = _section.Count - 1;
        if (level < shared)
            return start;

        if (!IsAfterBlankLine(source, _comments![start]))
        {
            int below = FindEndOfGroup(start, end, source);
            if (below < 0)
                return start;

            AssignComments(start, below, _section[level], TomlCommentPlace.Trailing);
            start = below;
            level--;
        }
        else if (!HasSections(_section[level]))
        {
            level--;
        }

        while (!isLast && level >= shared && start < end)
        {
            int apart = FindEndOfGroup(start, end, source);
            if (apart < 0)
                break;

            AssignComments(start, apart, _section[level], TomlCommentPlace.Trailing);
            start = apart;
            if (level > shared)
                level--;
        }

        return start;
    }

    /// <summary>
    /// Finds the end of a group of comments, which is where a blank line first follows one of them.
    /// </summary>
    /// <param name="start">The index of the first comment.</param>
    /// <param name="end">The index after the last comment to look at.</param>
    /// <param name="source">The source.</param>
    /// <returns>
    /// The index after the group's last comment, or <c>-1</c> when no blank line follows any of the comments.
    /// </returns>
    private int FindEndOfGroup(int start, int end, ReadOnlySpan<byte> source)
    {
        for (int i = start; i < end; i++)
        {
            if (IsBeforeBlankLine(source, _comments![i]))
                return i + 1;
        }

        return -1;
    }

    /// <summary>
    /// Determines whether a table holds a table or an array of tables, each of which is written as sections after the
    /// table's keys.
    /// </summary>
    /// <param name="table">The row of the table.</param>
    /// <returns><see langword="true" /> when the table is written as more than its own section.</returns>
    private bool HasSections(int table)
    {
        for (int child = _rows[table].FirstChild; child >= 0; child = _rows[child].NextSibling)
        {
            if (_rows[child].Kind == TomlReaderNodeKind.Table)
                return true;

            if (_rows[child].Kind == TomlReaderNodeKind.Array)
            {
                int element = _rows[child].FirstChild;
                if (element < 0)
                    continue;

                while (element >= 0 && _rows[element].Kind == TomlReaderNodeKind.Table)
                    element = _rows[element].NextSibling;

                if (element < 0)
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Assigns a range of comments to a row.
    /// </summary>
    /// <param name="start">The index of the first comment.</param>
    /// <param name="end">The index after the last comment.</param>
    /// <param name="row">The row.</param>
    /// <param name="place">Where the comments stand relative to the row's value.</param>
    private void AssignComments(int start, int end, int row, TomlCommentPlace place)
    {
        if (start >= end)
            return;

        List<TomlCommentSpan> comments = _comments!;
        for (int i = start; i < end; i++)
            comments[i] = comments[i] with { Row = row, Place = place };

        AddFlag(row, TomlReaderRowFlags.Commented);
    }

    /// <summary>
    /// Finds the end of the comments that wait.
    /// </summary>
    /// <param name="waiting">The index of the first of them.</param>
    /// <returns>The index after the last of them.</returns>
    private int FindEndOfWaiting(int waiting)
    {
        List<TomlCommentSpan> comments = _comments!;
        int end = waiting;
        while (end < comments.Count && comments[end].Row < 0)
            end++;

        return end;
    }

    /// <summary>
    /// Counts the rows two paths have in common from the root down.
    /// </summary>
    /// <param name="first">The first path.</param>
    /// <param name="second">The second path.</param>
    /// <returns>The number of rows.</returns>
    private static int CountShared(List<int> first, List<int> second)
    {
        int shared = 0;
        while (shared < first.Count && shared < second.Count && first[shared] == second[shared])
            shared++;

        return shared;
    }
}
