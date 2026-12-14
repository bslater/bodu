// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.InlineValueFrame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// The frame that holds the one value written between <see cref="WriteStartInlineValue" /> and
    /// <see cref="WriteEndInlineValue" />, as a document's root table holds a member's value.
    /// </summary>
    private sealed class InlineValueFrame
        : Frame
    {
        /// <summary>
        /// Gets the value written into the frame.
        /// </summary>
        /// <value>The value, or <see langword="null" /> before it has been written.</value>
        internal TomlWriterNode? Value { get; private set; }

        /// <inheritdoc />
        internal override void AddValue(TomlWriterNode node) => Value = node;
    }
}
