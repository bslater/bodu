// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ReadOnlyTree.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Test.Serialization;

/// <summary>
/// A collection of its own type, none of whose members can be set.
/// </summary>
public sealed class ReadOnlyTree
    : IEnumerable<ReadOnlyTree>
{
    /// <summary>The trees below this one.</summary>
    private readonly List<ReadOnlyTree> _children;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReadOnlyTree" /> class.
    /// </summary>
    /// <param name="children">The trees below this one.</param>
    public ReadOnlyTree(params ReadOnlyTree[] children)
    {
        _children = [.. children];
    }

    /// <summary>
    /// Creates a tree that holds itself, and so has no end.
    /// </summary>
    /// <returns>The tree.</returns>
    public static ReadOnlyTree CreateCycle()
    {
        var tree = new ReadOnlyTree();
        tree._children.Add(tree);

        return tree;
    }

    /// <inheritdoc />
    public IEnumerator<ReadOnlyTree> GetEnumerator() =>
        _children.GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
