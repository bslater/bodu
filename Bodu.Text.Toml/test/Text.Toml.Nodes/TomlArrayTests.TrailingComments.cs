// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlArrayTests.TrailingComments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Contains the member tests for <see cref="TomlArray.TrailingComments" />.
/// </summary>
public sealed partial class TomlArrayTests
{
    /// <summary>
    /// Gets trees with comments at the end of an array, with the text they write.
    /// </summary>
    /// <returns>One row per kind of node.</returns>
    public static IEnumerable<object[]> GetTrailingCommentTrees()
    {
        yield return [new CommentedTreeKat("an array", () => new() { ["a"] = WithTrailing(new TomlArray(1), " one", " two") }, "a = [\n    1,\n    # one\n    # two\n]\n")];
        yield return [new CommentedTreeKat("an empty array", () => new() { ["a"] = WithTrailing(new TomlArray(), " c") }, "a = [\n    # c\n]\n")];
        yield return [new CommentedTreeKat("an array of tables", () => new() { ["a"] = WithTrailing(new TomlArray(new TomlObject()), " c") }, "[[a]]\n\n# c\n")];
        yield return [new CommentedTreeKat("an array in an array", () => new() { ["a"] = new TomlArray(1, WithTrailing(new TomlArray(2), " c")) }, "a = [1, [\n        2,\n        # c\n    ]]\n")];
    }

    /// <summary>
    /// Verifies that a tree writes comments at the end of an array where they belong, and that its clone writes the same.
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
    /// Verifies that the list is empty for an array that has no comment, and is the same list each time.
    /// </summary>
    [TestMethod]
    public void TrailingComments_WhenArrayHasNone_ShouldBeOneEmptyList()
    {
        var array = new TomlArray();

        Assert.IsEmpty(array.TrailingComments);
        Assert.AreSame(array.TrailingComments, array.TrailingComments);
    }

    /// <summary>
    /// Adds comments to the end of an array.
    /// </summary>
    /// <param name="array">The array.</param>
    /// <param name="comments">The comments.</param>
    /// <returns>The array.</returns>
    private static TomlArray WithTrailing(TomlArray array, params string[] comments)
    {
        foreach (string comment in comments)
            array.TrailingComments.Add(comment);

        return array;
    }
}
