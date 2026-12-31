// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTextStylerTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Toml.Writer;

/// <summary>
/// Verifies the behavior of <see cref="TomlTextStyler" />, which rewrites values in the writer's own text.
/// </summary>
[TestClass]
public sealed partial class TomlTextStylerTests
{
    /// <summary>
    /// Writes to a buffer.
    /// </summary>
    /// <param name="target">The buffer.</param>
    private delegate void StylerWrite(TomlWriterBuffer target);

    /// <summary>
    /// Gets the text something writes to a buffer.
    /// </summary>
    /// <param name="write">What writes.</param>
    /// <returns>The text.</returns>
    private static string GetText(StylerWrite write)
    {
        var target = new TomlWriterBuffer();
        write(target);
        return Encoding.UTF8.GetString(target.WrittenSpan);
    }
}
