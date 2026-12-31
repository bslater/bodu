// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutWriter.Section.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

internal ref partial struct TomlLayoutWriter
{
    /// <summary>
    /// Describes one table of the document whose lines stand together: the root, a <c>[header]</c> section, or an
    /// element of an array of tables.
    /// </summary>
    private struct Section
    {
        /// <summary>The index of the first comment above the header, or of the header when it has none.</summary>
        public int Start;

        /// <summary>The index of the header; for the root, the same as <see cref="Start" />.</summary>
        public int Header;

        /// <summary>The index of the first line after the header.</summary>
        public int Body;

        /// <summary>The index after the last line, which leaves out the blank line before the next section.</summary>
        public int End;

        /// <summary>The number of keys in the header, or zero for the root.</summary>
        public int Depth;

        /// <summary>The index of the section of the table that holds this one, or -1 for the root.</summary>
        public int Parent;

        /// <summary>The width of the table written inline, with its key and the tables within it, or -1 when it cannot be.</summary>
        public int InlineWidth;
    }
}
