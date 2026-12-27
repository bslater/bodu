// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlEscapes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Identifies the escapes in a basic string, which decide the other forms the string can take.
/// </summary>
[Flags]
internal enum TomlEscapes
{
    /// <summary>
    /// The string has no escape.
    /// </summary>
    None = 0,

    /// <summary>
    /// The string has an escaped backslash or quotation mark, which a literal string holds as it is.
    /// </summary>
    Punctuation = 1,

    /// <summary>
    /// The string has an escaped tab, which a literal string holds as it is.
    /// </summary>
    Tab = 2,

    /// <summary>
    /// The string has an escaped line feed, which a multi-line string holds as it is.
    /// </summary>
    LineFeed = 4,

    /// <summary>
    /// The string has an escaped carriage return, which only a basic string holds reliably.
    /// </summary>
    CarriageReturn = 8,

    /// <summary>
    /// The string has another escaped control character, which only a form with escapes can hold.
    /// </summary>
    Control = 16,
}
