// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlCommentPlace.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// Identifies where a comment stands relative to the table, array or scalar it belongs to.
/// </summary>
internal enum TomlCommentPlace
{
    /// <summary>
    /// On a line of its own above the value.
    /// </summary>
    Leading,

    /// <summary>
    /// At the end of the value's line.
    /// </summary>
    Inline,

    /// <summary>
    /// On a line of its own at the end of the table or array, after what it holds.
    /// </summary>
    Trailing,
}
