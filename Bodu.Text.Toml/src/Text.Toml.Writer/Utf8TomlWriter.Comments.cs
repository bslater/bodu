// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.Comments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Runtime.CompilerServices;

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>The characters a comment cannot hold: the control characters other than a tab.</summary>
    private static readonly SearchValues<char> s_commentControls = CreateCommentControls(lineBreaks: true);

    /// <summary>The characters a comment of several lines cannot hold: the control characters other than a tab and those that break a line.</summary>
    private static readonly SearchValues<char> s_commentLineControls = CreateCommentControls(lineBreaks: false);

    /// <summary>
    /// Writes a comment on lines of its own, above what is written next.
    /// </summary>
    /// <param name="text">The comment text, without the leading <c>#</c>. Must not be <see langword="null" />.</param>
    /// <remarks>
    /// <para>
    /// The text follows the <c>#</c> as it is, so a comment that should read <c># note</c> is given as <c>" note"</c>.
    /// A line break in it starts another comment line.
    /// </para>
    /// <para>
    /// The comment belongs to the key, table or array element written next, and stays above it wherever the writer puts
    /// it; it can also be written between a property name and its value. When a table or an array ends next, the
    /// comment is the last thing in it. A comment written before the root table stands above the document, with a blank
    /// line after it.
    /// </para>
    /// <para>
    /// An array that holds a comment is written with one element per line. A table written inline, as an array element
    /// is when the array holds anything but tables, cannot hold a comment in TOML v1.0.0, so a comment written to it
    /// stands above the array element instead.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="text" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="text" /> contains a control character other than a tab or a line break, or an
    /// unpaired surrogate.
    /// </exception>
    /// <exception cref="InvalidOperationException">Thrown when the document is already complete.</exception>
    /// <example>
    /// <code language="csharp">
    ///<![CDATA[
    /// writer.WriteStartTable();
    /// writer.WriteComment(" The port the server listens on.");
    /// writer.WriteInteger("port", 8080);
    /// writer.WriteInlineComment(" above 1023");
    /// writer.WriteEndTable();
    ///
    /// // # The port the server listens on.
    /// // port = 8080 # above 1023
    ///]]>
    /// </code>
    /// </example>
    public readonly void WriteComment(string text)
    {
        ThrowHelper.ThrowIfNull(text);
        ThrowIfInvalidComment(text, s_commentLineControls);

        _state.WriteComment(text);
    }

    /// <summary>
    /// Writes a comment at the end of the line of what was written last.
    /// </summary>
    /// <param name="text">The comment text, without the leading <c>#</c>. Must not be <see langword="null" />.</param>
    /// <remarks>
    /// <para>
    /// The comment follows a value, the end of an array, or the start of a table, whose line is its header. A comment
    /// at the end of an array element follows the element's comma. The root table has no header, so a comment after its
    /// start joins those above the document.
    /// </para>
    /// <para>
    /// A comment inside a table that is written inline is moved as <see cref="WriteComment(string)" /> describes.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="text" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="text" /> contains a line break or another control character other than a tab, or an
    /// unpaired surrogate.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the document is already complete, or when what was written last leaves no line to end: a property
    /// name, a comment, the start of an array, the end of a table or of an array that holds only tables, or nothing.
    /// </exception>
    public readonly void WriteInlineComment(string text)
    {
        ThrowHelper.ThrowIfNull(text);
        ThrowIfInvalidInlineComment(text);

        _state.WriteInlineComment(text);
    }

    /// <summary>
    /// Throws when a comment cannot end a line as it is.
    /// </summary>
    /// <param name="text">The comment text.</param>
    /// <param name="paramName">The name of the argument that holds the text.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="text" /> contains a control character other than a tab, or an unpaired surrogate.
    /// </exception>
    internal static void ThrowIfInvalidInlineComment(string text, [CallerArgumentExpression(nameof(text))] string? paramName = null) =>
        ThrowIfInvalidComment(text, s_commentControls, paramName);

    /// <summary>
    /// Throws when a comment holds a character it cannot.
    /// </summary>
    /// <param name="text">The comment text.</param>
    /// <param name="controls">The control characters it cannot hold.</param>
    /// <param name="paramName">The name of the argument that holds the text.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="text" /> contains one of <paramref name="controls" />, or an unpaired surrogate.
    /// </exception>
    private static void ThrowIfInvalidComment(string text, SearchValues<char> controls, [CallerArgumentExpression(nameof(text))] string? paramName = null)
    {
        if (text.AsSpan().ContainsAny(controls))
            throw new ArgumentException(TomlResourceStrings.Arg_Invalid_TomlCommentCharacter, paramName);

        ThrowIfUnpairedSurrogate(text, paramName);
    }

    /// <summary>
    /// Creates the set of control characters a comment cannot hold.
    /// </summary>
    /// <param name="lineBreaks">Whether the set holds the characters that break a line.</param>
    /// <returns>The set.</returns>
    private static SearchValues<char> CreateCommentControls(bool lineBreaks)
    {
        var controls = new List<char> { '\u007f' };
        for (char c = '\0'; c < ' '; c++)
        {
            if (c != '\t' && (lineBreaks || c is not ('\r' or '\n')))
                controls.Add(c);
        }

        return SearchValues.Create(controls.ToArray());
    }
}
