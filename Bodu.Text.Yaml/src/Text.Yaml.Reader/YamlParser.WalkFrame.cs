// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParser.WalkFrame.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

internal sealed partial class YamlParser
{
    /// <summary>
    /// A frame of the explicit-stack walks over the resolved node graph: the node being visited, the next of its
    /// children to visit, and, for the expansion budget, the node count accumulated so far.
    /// </summary>
    private struct WalkFrame
    {
        /// <summary>The resolved row index of the node being visited.</summary>
        public int Node;

        /// <summary>The row index of the next child to visit, or <c>-1</c> when every child has been visited.</summary>
        public int NextChild;

        /// <summary>The number of nodes the node expands to, counted so far.</summary>
        public long Accumulated;

        /// <summary>
        /// Initializes a new instance of the <see cref="WalkFrame" /> struct.
        /// </summary>
        /// <param name="node">The resolved row index of the node being visited.</param>
        /// <param name="nextChild">The row index of the node's first child, or <c>-1</c> when it has none.</param>
        /// <param name="accumulated">The node count the frame starts with.</param>
        public WalkFrame(int node, int nextChild, long accumulated)
        {
            Node = node;
            NextChild = nextChild;
            Accumulated = accumulated;
        }
    }
}
