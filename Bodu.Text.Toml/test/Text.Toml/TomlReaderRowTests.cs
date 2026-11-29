// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlReaderRowTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the behavior of <see cref="TomlReaderRow" />, the row a parse appends for every table, array and scalar: its
/// 32-byte layout, in which a scalar's payload shares its bytes with a container's child links, and the span by which
/// it holds its key.
/// </summary>
[TestClass]
public sealed partial class TomlReaderRowTests
{
    /// <summary>
    /// Creates a scalar row holding the supplied payload, as the builder appends one.
    /// </summary>
    /// <param name="bits">The scalar's packed payload.</param>
    /// <param name="offsetMinutes">The UTC offset in whole minutes, for an offset date-time.</param>
    /// <returns>The scalar row.</returns>
    private static TomlReaderRow Scalar(long bits, short offsetMinutes = 0) =>
        new()
        {
            Kind = TomlReaderNodeKind.Scalar,
            TokenType = TomlTokenType.Integer,
            ScalarBits = bits,
            ScalarOffsetMinutes = offsetMinutes,
            Offset = 7,
            NextSibling = -1,
        };
}
