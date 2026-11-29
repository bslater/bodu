// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlKeyIndex.Slot.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Reader;

internal partial struct TomlKeyIndex
{
    /// <summary>
    /// A slot of the index: the hash of a table's row and a key, the table's row, and the row of the child the key
    /// names, or a child row of zero for a free slot.
    /// </summary>
    private readonly struct Slot
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Slot" /> struct.
        /// </summary>
        /// <param name="hash">The hash of the table's row and the key.</param>
        /// <param name="table">The row of the table.</param>
        /// <param name="child">The row of the child the key names.</param>
        public Slot(int hash, int table, int child)
        {
            Hash = hash;
            Table = table;
            Child = child;
        }

        /// <summary>
        /// Gets the hash of the table's row and the key.
        /// </summary>
        /// <value>The hash, compared before the rows so that most slots a lookup passes are rejected at once.</value>
        public int Hash { get; }

        /// <summary>
        /// Gets the row of the table.
        /// </summary>
        /// <value>The table's row index.</value>
        public int Table { get; }

        /// <summary>
        /// Gets the row of the child the key names.
        /// </summary>
        /// <value>The child's row index, or zero for a free slot.</value>
        public int Child { get; }
    }
}
