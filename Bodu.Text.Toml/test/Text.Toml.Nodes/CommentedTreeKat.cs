// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CommentedTreeKat.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Represents a node tree with comments and the text it writes.
/// </summary>
/// <param name="Name">The name of the row.</param>
/// <param name="Create">Creates the tree.</param>
/// <param name="Expected">The text the tree writes.</param>
public sealed record CommentedTreeKat(string Name, Func<TomlObject> Create, string Expected)
    : IKat
{
    /// <inheritdoc />
    public override string ToString() =>
        Name;
}
