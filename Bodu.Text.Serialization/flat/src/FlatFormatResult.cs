// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatFormatResult.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

/// <summary>
/// Identifies what a typed format of a member's value produced, for <see cref="FlatMemberAccessor" /> and
/// <see cref="FlatScalarCodec{T}" />.
/// </summary>
internal enum FlatFormatResult
{
    /// <summary>
    /// The member's ignore condition leaves the value out, so nothing is written for it.
    /// </summary>
    Skipped = 0,

    /// <summary>
    /// The text is in the UTF-8 buffer: ASCII text that holds no white space, quote, backslash, <c>#</c> or line break,
    /// which DotEnv and INI write as it is. The text of a <see langword="null" /> value is empty.
    /// </summary>
    Utf8,

    /// <summary>
    /// The text is a string, which each writer writes as it writes any other string, quoting or checking it.
    /// </summary>
    String,
}
