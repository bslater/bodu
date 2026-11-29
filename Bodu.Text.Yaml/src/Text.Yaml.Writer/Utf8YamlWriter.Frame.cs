// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlWriter.Frame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Writer;

public ref partial struct Utf8YamlWriter
{
    /// <summary>
    /// Tracks the emission state of an open container.
    /// </summary>
    /// <remarks>
    /// A key is held as its formatted scalar, and, when it was formatted once for every instance of a type, also as
    /// that scalar's UTF-8 bytes, which are copied rather than encoded each time.
    /// </remarks>
    internal struct Frame
    {
        /// <summary>
        /// Gets or sets a value indicating whether the container is a mapping.
        /// </summary>
        /// <value><see langword="true" /> for a mapping; <see langword="false" /> for a sequence.</value>
        internal bool IsMapping { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the container is the document root.
        /// </summary>
        /// <value><see langword="true" /> for the root container.</value>
        internal bool IsRoot { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the container's lead has been emitted (or it has produced any
        /// entry).
        /// </summary>
        /// <value><see langword="true" /> once the container has started.</value>
        internal bool Started { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the container is introduced by a sequence dash.
        /// </summary>
        /// <value><see langword="true" /> when a dash introduces the container.</value>
        internal bool LeadDash { get; set; }

        /// <summary>
        /// Gets or sets the indentation at which the container's entries are written.
        /// </summary>
        /// <value>The entry indentation.</value>
        internal int EntryIndent { get; set; }

        /// <summary>
        /// Gets or sets the indentation at which the container's introducing lead is written.
        /// </summary>
        /// <value>The lead indentation.</value>
        internal int LeadIndent { get; set; }

        /// <summary>
        /// Gets or sets the formatted key that introduces the container when its parent is a mapping.
        /// </summary>
        /// <value>The formatted lead key, or <see langword="null" />.</value>
        internal string? LeadKey { get; set; }

        /// <summary>
        /// Gets or sets the UTF-8 bytes of <see cref="LeadKey" /> when they were encoded once, or
        /// <see langword="null" /> when the key is encoded as it is written.
        /// </summary>
        /// <value>The lead key's bytes, or <see langword="null" />.</value>
        internal byte[]? LeadKeyUtf8 { get; set; }

        /// <summary>
        /// Gets or sets, for a mapping, the formatted key awaiting its value.
        /// </summary>
        /// <value>The formatted pending key, or <see langword="null" />.</value>
        internal string? PendingKey { get; set; }

        /// <summary>
        /// Gets or sets the UTF-8 bytes of <see cref="PendingKey" /> when they were encoded once, or
        /// <see langword="null" /> when the key is encoded as it is written.
        /// </summary>
        /// <value>The pending key's bytes, or <see langword="null" />.</value>
        internal byte[]? PendingKeyUtf8 { get; set; }
    }
}
