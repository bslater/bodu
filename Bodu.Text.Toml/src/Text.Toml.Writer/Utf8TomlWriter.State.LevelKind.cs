// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlWriter.State.LevelKind.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public ref partial struct Utf8TomlWriter
{
    private sealed partial class State
    {
        /// <summary>
        /// Identifies what an open container of a rendered document is, which decides where its content is written.
        /// </summary>
        private enum LevelKind : byte
        {
            /// <summary>
            /// A table written as lines: the root, a <c>[header]</c> section, or an element of an array of tables.
            /// </summary>
            Table,

            /// <summary>
            /// A table written inline as <c>{ k = v }</c>, an element or member of an inline container.
            /// </summary>
            InlineTable,

            /// <summary>
            /// A <see cref="Table" /> with a key whose value, not yet written, is written on the key's line whatever it
            /// is. The value makes the level a <see cref="Table" /> again as it starts.
            /// </summary>
            InlineMember,

            /// <summary>
            /// An array written inline as <c>[v1, v2]</c>.
            /// </summary>
            InlineArray,

            /// <summary>
            /// A member array its converter declared holds only tables, written as a run of <c>[[header]]</c> sections.
            /// </summary>
            TableArray,

            /// <summary>
            /// A member array whose first element, not yet written, decides how it is written.
            /// </summary>
            PendingArray,

            /// <summary>
            /// A container buffered as a value tree, as the writer buffers every container when the serializer does not
            /// drive it: a member array whose first element is a table, and everything inside it.
            /// </summary>
            Buffered,
        }
    }
}
