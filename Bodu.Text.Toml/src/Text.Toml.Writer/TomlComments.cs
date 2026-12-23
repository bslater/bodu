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
    /// <summary>
    /// Gets or sets the comments on the lines above the value.
    /// </summary>
    /// <value>The comments in order, or <see langword="null" /> when there are none.</value>
    internal List<string>? Leading { get; set; }

    /// <summary>
    /// Gets or sets the comment at the end of the value's line, which is the header line of a table that has one.
    /// </summary>
    /// <value>The comment, or <see langword="null" /> when there is none.</value>
    internal string? Inline { get; set; }

    /// <summary>
    /// Gets or sets the comments after the last member of a table or the last element of an array.
    /// </summary>
    /// <value>The comments in order, or <see langword="null" /> when there are none.</value>
    internal List<string>? Trailing { get; set; }
}
