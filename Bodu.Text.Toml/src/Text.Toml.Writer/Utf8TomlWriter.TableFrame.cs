// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.TableFrame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    /// <summary>
    /// An open table frame building its key/value pairs and tracking the pending key.
    /// </summary>
    private sealed class TableFrame
        : Frame
    {
        /// <summary>
        /// Gets the table being built.
        /// </summary>
        /// <value>The table.</value>
        internal TomlTableWriterNode Table { get; } = new();

        /// <summary>
        /// Gets or sets the key awaiting its value.
        /// </summary>
        /// <value>The pending key, or <see langword="null" /> when none is pending.</value>
        internal string? PendingKey { get; set; }

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">
        /// Thrown when no property name is pending for the value.
        /// </exception>
        internal override void AddValue(TomlWriterNode node)
        {
            if (PendingKey is not { } key)
                throw new InvalidOperationException(TomlResourceStrings.Op_Invalid_WriterValueWithoutKey);

            Table.Add(key, node);
            PendingKey = null;
        }
    }
}
