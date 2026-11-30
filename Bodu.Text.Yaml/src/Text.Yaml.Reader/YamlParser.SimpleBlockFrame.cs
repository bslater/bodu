// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockFrame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// An open sequence or mapping of a document read in the simple block form: its row, the column of its entries, the
    /// children linked to it so far, and, for a mapping, where its keys begin on the key stack.
    /// </summary>
    private struct SimpleBlockFrame
    {
        /// <summary>The row index of the container.</summary>
        public int Row;

        /// <summary>The column at which each key of the mapping, or each dash of the sequence, begins.</summary>
        public int Indent;

        /// <summary>The row index of the first child, or <c>-1</c> while the container has none.</summary>
        public int FirstChild;

        /// <summary>The row index of the last child, or <c>-1</c> while the container has none.</summary>
        public int LastChild;

        /// <summary>The number of children linked to the container.</summary>
        public int Count;

        /// <summary>The index on the key stack of the mapping's first key, and the height the stack returns to when the container closes.</summary>
        public int KeyBase;

        /// <summary>The filter of a mapping's keys: two bits set for each key, chosen by its hash.</summary>
        public ulong Filter;

        /// <summary>The open-addressed table of a mapping too large to scan, holding one more than the stack index of each key, or <see langword="null" /> while the keys are scanned.</summary>
        public int[]? Table;

        /// <summary>Indicates whether the container is a mapping rather than a sequence.</summary>
        public bool IsMapping;
    }
}
