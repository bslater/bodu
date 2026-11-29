// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.Frame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// The base for an open container frame of a buffered document.
    /// </summary>
    private abstract class Frame
    {
        /// <summary>
        /// Adds a completed value to the frame.
        /// </summary>
        /// <param name="node">The value node.</param>
        internal abstract void AddValue(TomlWriterNode node);
    }
}
