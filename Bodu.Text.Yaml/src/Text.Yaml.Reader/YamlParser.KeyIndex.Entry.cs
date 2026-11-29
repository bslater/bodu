// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.KeyIndex.Entry.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// Holds the entry type of the parse's key index.
    /// </summary>
    private sealed partial class KeyIndex
    {
        /// <summary>
        /// A slot of the table: the generation that added it, the key's hash, its owner, and the row that holds it.
        /// </summary>
        private struct Entry
        {
            /// <summary>The generation that added the entry; the slot is free when it is not the index's current one.</summary>
            public int Generation;

            /// <summary>The hash of the key with its owner.</summary>
            public int Hash;

            /// <summary>The mapping that owns the key.</summary>
            public int Owner;

            /// <summary>The row that holds the key.</summary>
            public int Row;
        }
    }
}
