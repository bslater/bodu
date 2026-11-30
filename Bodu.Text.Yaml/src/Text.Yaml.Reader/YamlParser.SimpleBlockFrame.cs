// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.SimpleBlockFrame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// The children of an open sequence or mapping of a document read in the simple block form, linked to it so far,
    /// and, for a mapping, where its keys begin on the key stack and how they are found.
    /// </summary>
    private struct SimpleBlockFrame
    {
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
    }
}
