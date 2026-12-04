// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlReaderStore.NodeProperties.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlReaderStore
{
    /// <summary>
    /// The anchor and tag of a node that has either, which few nodes have, so a row holds only the index of its entry.
    /// </summary>
    private struct NodeProperties
    {
        /// <summary>The one-based index of the anchor's name in the store's name table, or zero when the node has no anchor.</summary>
        public int Anchor;

        /// <summary>The one-based index of the tag's name in the store's name table, or zero when the node has no tag.</summary>
        public int Tag;
    }
}
