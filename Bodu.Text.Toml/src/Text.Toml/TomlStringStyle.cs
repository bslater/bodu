// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlStringStyle.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml;

/// <summary>
/// Specifies which of TOML's string forms a string value is written in.
/// </summary>
/// <remarks>
/// <para>
/// The style is a preference, and never changes the value: a string the form cannot hold is written with escapes, on
/// one line or several. A literal form holds no control character but a tab, and not its own delimiter, and a form of
/// several lines is not given to a string that holds a carriage return.
/// </para>
/// <para>
/// A string takes more than one line only as the value of a <c>key = value</c> line. In an array or an inline table,
/// <see cref="MultiLine" /> is written as <see cref="Basic" />, and <see cref="MultiLineLiteral" /> as
/// <see cref="Literal" />.
/// </para>
/// </remarks>
public enum TomlStringStyle
{
    /// <summary>
    /// The string is written between quotation marks, <c>"C:\\temp"</c>, with escapes.
    /// </summary>
    Basic = 0,

    /// <summary>
    /// The string is written between apostrophes, <c>'C:\temp'</c>, where nothing is escaped.
    /// </summary>
    Literal = 1,

    /// <summary>
    /// The string is written on lines of its own between groups of three quotation marks, with its line feeds as they
    /// are and the escapes its other characters need.
    /// </summary>
    MultiLine = 2,

    /// <summary>
    /// The string is written on lines of its own between groups of three apostrophes, where nothing is escaped.
    /// </summary>
    MultiLineLiteral = 3,
}
