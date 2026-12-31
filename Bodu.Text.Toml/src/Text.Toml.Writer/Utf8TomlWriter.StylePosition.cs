// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.StylePosition.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// Holds the state of the writer where the value of a member that has a style starts.
    /// </summary>
    /// <param name="Depth">The number of open containers.</param>
    /// <param name="Document">The length of the rendered document.</param>
    /// <param name="Late">The length of the late lines.</param>
    internal readonly record struct StylePosition(int Depth, int Document, int Late);
}
