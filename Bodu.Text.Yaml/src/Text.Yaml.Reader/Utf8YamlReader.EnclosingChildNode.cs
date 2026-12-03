// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReader.EnclosingChildNode.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Reader;

public ref partial struct Utf8YamlReader
{
    /// <summary>
    /// Holds the current child of an open container deeper than the reader holds inline, in a list from the deepest
    /// container out.
    /// </summary>
    /// <remarks>
    /// A node never changes once it is made, so the copies of a reader share their lists safely: entering a container
    /// adds a node in front of the reader's own list, and closing one moves the reader's own reference to the next
    /// node, leaving every other copy's list as it was. Only aliases nest the walk deep enough to need a node.
    /// </remarks>
    private sealed class EnclosingChildNode
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="EnclosingChildNode" /> class.
        /// </summary>
        /// <param name="current">The row of the container's current child.</param>
        /// <param name="outer">
        /// The node of the container that holds this one, or <see langword="null" /> when that container's child is
        /// held inline.
        /// </param>
        internal EnclosingChildNode(int current, EnclosingChildNode? outer)
        {
            Current = current;
            Outer = outer;
        }

        /// <summary>
        /// Gets the row of the container's current child.
        /// </summary>
        /// <value>The child's row index.</value>
        internal int Current { get; }

        /// <summary>
        /// Gets the node of the container that holds this one.
        /// </summary>
        /// <value>The next node out; or <see langword="null" /> when the holder's child is held inline.</value>
        internal EnclosingChildNode? Outer { get; }
    }
}
