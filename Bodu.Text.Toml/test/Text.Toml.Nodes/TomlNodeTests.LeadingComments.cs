// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.LeadingComments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Contains the member tests for <see cref="TomlNode.LeadingComments" />.
/// </summary>
public sealed partial class TomlNodeTests
{
    /// <summary>
    /// Gets trees with leading comments, with the text they write.
    /// </summary>
    /// <returns>One row per kind of node.</returns>
    public static IEnumerable<object[]> GetLeadingCommentTrees()
    {
        yield return [new CommentedTreeKat("a value", () => new() { ["a"] = WithLeading(1, " one", " two") }, "# one\n# two\na = 1\n")];
        yield return [new CommentedTreeKat("a table", () => new() { ["t"] = WithLeading(new TomlObject(), " c") }, "# c\n[t]\n")];
        yield return [new CommentedTreeKat("an array", () => new() { ["a"] = WithLeading(new TomlArray(1), " c") }, "# c\na = [1]\n")];
        yield return [new CommentedTreeKat("an array element", () => new() { ["a"] = new TomlArray(1, WithLeading("b", " c")) }, "a = [\n    1,\n    # c\n    \"b\",\n]\n")];
        yield return [new CommentedTreeKat("a table in an array", () => new() { ["a"] = new TomlArray(1, WithLeading(new TomlObject(), " c")) }, "a = [\n    1,\n    # c\n    {},\n]\n")];
        yield return [new CommentedTreeKat("an array of tables and its first element", () => new() { ["a"] = WithLeading(new TomlArray(WithLeading(new TomlObject(), " element"), new TomlObject()), " array") }, "# array\n# element\n[[a]]\n\n[[a]]\n")];
        yield return [new CommentedTreeKat("a root table", () => WithLeading(new TomlObject { ["a"] = 1 }, " c"), "# c\n\na = 1\n")];
        yield return [new CommentedTreeKat("a value, over two lines", () => new() { ["a"] = WithLeading(1, "x\ny") }, "#x\n#y\na = 1\n")];
    }

    /// <summary>
    /// Verifies that a tree writes leading comments where they belong, and that its clone writes the same.
    /// </summary>
    /// <param name="kat">The tree and its text.</param>
    [TestMethod]
    [DynamicData(nameof(GetLeadingCommentTrees), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void LeadingComments_WhenSetOnAnyNode_ShouldBeWrittenInPlace(CommentedTreeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        TomlObject tree = kat.Create();

        Assert.AreEqual(kat.Expected, tree.ToString());
        Assert.AreEqual(kat.Expected, tree.DeepClone().ToString());
    }

    /// <summary>
    /// Verifies that the list is empty for a node of each kind that has no comment, and is the same list each time.
    /// </summary>
    [TestMethod]
    public void LeadingComments_WhenNodeHasNone_ShouldBeOneEmptyList()
    {
        foreach (TomlNode node in new TomlNode[] { "text", 1, new TomlObject(), new TomlArray() })
        {
            Assert.IsEmpty(node.LeadingComments);
            Assert.AreSame(node.LeadingComments, node.LeadingComments);
        }
    }

    /// <summary>
    /// Verifies that threads that read a node's comments at once are given the same list, and leave its value intact.
    /// </summary>
    [TestMethod]
    public void LeadingComments_WhenReadByManyThreads_ShouldBeOneList()
    {
        for (int round = 0; round < 200; round++)
        {
            TomlNode node = "text";
            var lists = new IList<string>[8];

            Parallel.For(0, lists.Length, i => lists[i] = node.LeadingComments);

            foreach (IList<string> list in lists)
                Assert.AreSame(node.LeadingComments, list);

            Assert.AreEqual("text", node.GetValue<string>());
        }
    }

    /// <summary>
    /// Verifies that a comment a document cannot hold makes the write throw.
    /// </summary>
    [TestMethod]
    public void LeadingComments_WhenTextCannotBeInAComment_ShouldThrowWhenWritten()
    {
        var root = new TomlObject { ["a"] = WithLeading(1, "x\0y") };

        _ = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = root.ToUtf8Bytes();
        });
    }
}
