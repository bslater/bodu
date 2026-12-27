// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlIntegerFormat.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml;

/// <summary>
/// Specifies the base an integer is written in.
/// </summary>
/// <remarks>
/// TOML has no negative form for any base but ten, so a negative integer is written in decimal whatever the format.
/// </remarks>
public enum TomlIntegerFormat
{
    /// <summary>
    /// The integer is written in base ten, <c>493</c>.
    /// </summary>
    Decimal = 0,

    /// <summary>
    /// The integer is written in base sixteen, <c>0x1ED</c>.
    /// </summary>
    Hexadecimal = 1,

    /// <summary>
    /// The integer is written in base eight, <c>0o755</c>.
    /// </summary>
    Octal = 2,

    /// <summary>
    /// The integer is written in base two, <c>0b111101101</c>.
    /// </summary>
    Binary = 3,
}
