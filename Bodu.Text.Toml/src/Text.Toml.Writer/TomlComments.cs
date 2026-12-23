// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlComments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Holds the comments of one value: those above it, the one at the end of its line, and those at the end of the table
/// or array it is.
/// </summary>
/// <remarks>
/// Each comment is the text after its <c>#</c>. Few values have a comment, so a value holds this object only once it is
/// given one.
/// </remarks>
internal sealed class TomlComments
{
    /// <summary>The comments on the lines above the value; <see langword="null" /> when there are none.</summary>
    private List<string>? _leading;

    /// <summary>The comments at the end of the table or array; <see langword="null" /> when there are none.</summary>
    private List<string>? _trailing;

    /// <summary>
    /// Gets or sets the comments on the lines above the value.
    /// </summary>
    /// <value>The comments in order, or <see langword="null" /> when there are none.</value>
    internal List<string>? Leading
    {
        get => _leading;
        set => _leading = value;
    }

    /// <summary>
    /// Gets or sets the comment at the end of the value's line, which is the header line of a table that has one.
    /// </summary>
    /// <value>The comment, or <see langword="null" /> when there is none.</value>
    internal string? Inline { get; set; }

    /// <summary>
    /// Gets or sets the comments after the last member of a table or the last element of an array.
    /// </summary>
    /// <value>The comments in order, or <see langword="null" /> when there are none.</value>
    internal List<string>? Trailing
    {
        get => _trailing;
        set => _trailing = value;
    }

    /// <summary>
    /// Gets the text of the string value the comments belong to, which a node holds here once it has comments.
    /// </summary>
    /// <value>The text, or <see langword="null" /> for any other value.</value>
    internal string? Text { get; init; }

    /// <summary>
    /// Gets a value indicating whether there is a comment above the value or at the end of its line.
    /// </summary>
    /// <value><see langword="true" /> when there is one; otherwise <see langword="false" />.</value>
    internal bool IsAround =>
        _leading is { Count: > 0 } || Inline is not null;

    /// <summary>
    /// Gets the list of the comments above the value, creating it if there is none.
    /// </summary>
    /// <returns>The list, which is the same for every thread that asks at once.</returns>
    internal List<string> EnsureLeading() =>
        Ensure(ref _leading);

    /// <summary>
    /// Gets the list of the comments at the end of the table or array, creating it if there is none.
    /// </summary>
    /// <returns>The list, which is the same for every thread that asks at once.</returns>
    internal List<string> EnsureTrailing() =>
        Ensure(ref _trailing);

    /// <summary>
    /// Copies the comments above another value and at the end of its line.
    /// </summary>
    /// <param name="source">The comments of the other value.</param>
    internal void CopyAround(TomlComments source)
    {
        _leading = Copy(source._leading);
        Inline = source.Inline;
    }

    /// <summary>
    /// Creates a copy that changes to this object, and to its lists, do not reach.
    /// </summary>
    /// <returns>The copy.</returns>
    internal TomlComments Clone() =>
        new()
        {
            Leading = Copy(_leading),
            Inline = Inline,
            Trailing = Copy(_trailing),
            Text = Text,
        };

    /// <summary>
    /// Writes the comments above the value.
    /// </summary>
    /// <param name="writer">The destination writer, which is about to write the value.</param>
    internal void WriteLeading(Utf8TomlWriter writer) =>
        Write(_leading, writer);

    /// <summary>
    /// Writes the comment at the end of the value's line.
    /// </summary>
    /// <param name="writer">The destination writer, which has just written the value or started its section.</param>
    internal void WriteInline(Utf8TomlWriter writer)
    {
        if (Inline is { } text)
            writer.WriteInlineComment(text);
    }

    /// <summary>
    /// Writes the comment at the end of the value's line on a line above the value, which has no line of its own.
    /// </summary>
    /// <param name="writer">The destination writer, which is about to write the value.</param>
    internal void WriteInlineAbove(Utf8TomlWriter writer)
    {
        if (Inline is { } text)
            writer.WriteComment(text);
    }

    /// <summary>
    /// Writes the comments at the end of the table or array.
    /// </summary>
    /// <param name="writer">The destination writer, which is about to end the table or array.</param>
    internal void WriteTrailing(Utf8TomlWriter writer) =>
        Write(_trailing, writer);

    /// <summary>
    /// Writes a list of comments, each on a line of its own.
    /// </summary>
    /// <param name="comments">The comments, or <see langword="null" />.</param>
    /// <param name="writer">The destination writer.</param>
    private static void Write(List<string>? comments, Utf8TomlWriter writer)
    {
        if (comments is null)
            return;

        foreach (string text in comments)
            writer.WriteComment(text);
    }

    /// <summary>
    /// Copies a list of comments.
    /// </summary>
    /// <param name="comments">The comments, or <see langword="null" />.</param>
    /// <returns>The copy, or <see langword="null" /> when there are no comments.</returns>
    private static List<string>? Copy(List<string>? comments) =>
        comments is { Count: > 0 } ? [.. comments] : null;

    /// <summary>
    /// Gets a list, creating it if there is none.
    /// </summary>
    /// <param name="list">The location of the list.</param>
    /// <returns>The list.</returns>
    /// <remarks>
    /// Threads may read one tree at once, and reading a list of comments creates it, so the first list published is the
    /// one every thread is given.
    /// </remarks>
    private static List<string> Ensure(ref List<string>? list)
    {
        if (list is { } existing)
            return existing;

        var created = new List<string>();
        return Interlocked.CompareExchange(ref list, created, null) ?? created;
    }
}
