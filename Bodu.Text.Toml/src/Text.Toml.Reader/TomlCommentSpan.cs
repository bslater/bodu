// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlCommentSpan.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Reader;

/// <summary>
/// Describes a comment of a parsed document: the row it belongs to and the bytes of its text.
/// </summary>
/// <param name="Row">
/// The index of the row of the table, array or scalar the comment belongs to, or <c>-1</c> until it is known.
/// </param>
/// <param name="Place">Where the comment stands relative to the row's value.</param>
/// <param name="Start">The offset in the source of the text after the comment's <c>#</c>.</param>
/// <param name="Length">The number of bytes in the text.</param>
internal readonly record struct TomlCommentSpan(int Row, TomlCommentPlace Place, int Start, int Length);
