// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriterTests.RandomOperation.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

public sealed partial class Utf8TomlWriterTests
{
    /// <summary>
    /// One operation of a random document: the member called and its argument.
    /// </summary>
    /// <param name="Kind">The member called.</param>
    /// <param name="Text">The key or string written, which may be <see langword="null" />.</param>
    /// <param name="Integer">The integer, Boolean (non-zero for <see langword="true" />), ticks or day number written.</param>
    /// <param name="Float">The float written.</param>
    /// <param name="Offset">The offset of an offset date-time, in minutes.</param>
    /// <param name="Keys">The keys handed to the table.</param>
    private readonly record struct RandomOperation(
        RandomOperationKind Kind,
        string? Text = null,
        long Integer = 0,
        double Float = 0,
        int Offset = 0,
        TomlPropertyKeys? Keys = null);
}
