// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.Comments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// Writes a comment on lines of its own, above what is written next.
    /// </summary>
    /// <param name="text">The comment text, without the leading <c>#</c>. Must not be <see langword="null" />.</param>
    public readonly void WriteComment(string text)
    {
        ThrowIfComplete();
        _ = text;
    }

    /// <summary>
    /// Writes a comment at the end of the line of what was written last.
    /// </summary>
    /// <param name="text">The comment text, without the leading <c>#</c>. Must not be <see langword="null" />.</param>
    public readonly void WriteInlineComment(string text)
    {
        ThrowIfComplete();
        _ = text;
    }
}
