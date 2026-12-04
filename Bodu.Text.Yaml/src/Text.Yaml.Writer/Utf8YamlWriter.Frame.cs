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
    /// A key is held as its formatted scalar, or, when it was formatted once for every instance of a type, as the
    /// <see cref="YamlEncodedKey" /> that holds that scalar with its UTF-8 bytes, which are copied rather than encoded
    /// each time. A key awaiting its value is held by the writer state rather than a frame, since only the innermost
    /// container can have one.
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
        /// Gets or sets the key that introduces the container when its parent is a mapping: its formatted scalar, or
        /// the <see cref="YamlEncodedKey" /> it was formatted once as.
        /// </summary>
        /// <value>The lead key, or <see langword="null" />.</value>
        internal object? LeadKey { get; set; }
    }
}
