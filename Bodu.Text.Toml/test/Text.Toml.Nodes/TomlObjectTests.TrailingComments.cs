// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObjectTests.TrailingComments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Contains the member tests for <see cref="TomlObject.TrailingComments" />.
/// </summary>
public sealed partial class TomlObjectTests
{
    /// <summary>
    /// Gets trees with comments at the end of a table, with the text they write.
    /// </summary>
    /// <returns>One row per kind of node.</returns>
    public static IEnumerable<object[]> GetTrailingCommentTrees()
    {
        yield return [new CommentedTreeKat("a root table of keys", () => WithTrailing(new TomlObject { ["a"] = 1 }, " one", " two"), "a = 1\n# one\n# two\n")];
        yield return [new CommentedTreeKat("a root table of tables", () => WithTrailing(new TomlObject { ["t"] = new TomlObject() }, " c"), "[t]\n\n# c\n")];
        yield return [new CommentedTreeKat("an empty root table", () => WithTrailing(new TomlObject(), " c"), "# c\n")];
        yield return [new CommentedTreeKat("a table", () => new() { ["t"] = WithTrailing(new TomlObject { ["a"] = 1 }, " c"), ["u"] = new TomlObject() }, "[t]\na = 1\n# c\n\n[u]\n")];
        yield return [new CommentedTreeKat("a table of tables", () => new() { ["t"] = WithTrailing(new TomlObject { ["u"] = new TomlObject() }, " c") }, "[t]\n\n[t.u]\n\n# c\n")];
        yield return [new CommentedTreeKat("a table in an array", () => new() { ["a"] = new TomlArray(1, WithTrailing(new TomlObject { ["k"] = 2 }, " c")) }, "a = [\n    1,\n    # c\n    { k = 2 },\n]\n")];
    }

    /// <summary>
    /// Verifies that a tree writes comments at the end of a table where they belong, and that its clone writes the same.
    /// </summary>
    /// <param name="kat">The tree and its text.</param>
    [TestMethod]
    [DynamicData(nameof(GetTrailingCommentTrees), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void TrailingComments_WhenSetOnAnyNode_ShouldBeWrittenInPlace(CommentedTreeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        TomlObject tree = kat.Create();

        Assert.AreEqual(kat.Expected, tree.ToString());
        Assert.AreEqual(kat.Expected, tree.DeepClone().ToString());
    }

    /// <summary>
    /// Verifies that the list is empty for a table that has no comment, and is the same list each time.
    /// </summary>
    [TestMethod]
    public void TrailingComments_WhenTableHasNone_ShouldBeOneEmptyList()
    {
        var table = new TomlObject();

        Assert.IsEmpty(table.TrailingComments);
        Assert.AreSame(table.TrailingComments, table.TrailingComments);
    }

    /// <summary>
    /// Adds comments to the end of a table.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="comments">The comments.</param>
    /// <returns>The table.</returns>
    private static TomlObject WithTrailing(TomlObject table, params string[] comments)
    {
        foreach (string comment in comments)
            table.TrailingComments.Add(comment);

        return table;
    }
}
