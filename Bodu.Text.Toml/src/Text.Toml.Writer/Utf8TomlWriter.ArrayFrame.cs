// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.ArrayFrame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// An open array frame building its elements.
    /// </summary>
    private sealed class ArrayFrame
        : Frame
    {
        /// <summary>
        /// Gets the array being built.
        /// </summary>
        /// <value>The array.</value>
        internal TomlArrayWriterNode Array { get; } = new();

        /// <inheritdoc />
        internal override void AddValue(TomlWriterNode node) => Array.Add(node);
    }
}
