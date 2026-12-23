// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.InlineComment.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Contains the member tests for <see cref="TomlNode.InlineComment" />.
/// </summary>
public sealed partial class TomlNodeTests
{
    /// <summary>
    /// Gets trees with inline comments, with the text they write.
    /// </summary>
    /// <returns>One row per kind of node.</returns>
    public static IEnumerable<object[]> GetInlineCommentTrees()
    {
        yield return [new CommentedTreeKat("a value", () => new() { ["a"] = WithInline(1, " c") }, "a = 1 # c\n")];
        yield return [new CommentedTreeKat("an array", () => new() { ["a"] = WithInline(new TomlArray(1), " c") }, "a = [1] # c\n")];
        yield return [new CommentedTreeKat("an empty array", () => new() { ["a"] = WithInline(new TomlArray(), " c") }, "a = [] # c\n")];
        yield return [new CommentedTreeKat("a table", () => new() { ["t"] = WithInline(new TomlObject { ["k"] = 1 }, " c") }, "[t] # c\nk = 1\n")];
        yield return [new CommentedTreeKat("an array element", () => new() { ["a"] = new TomlArray(WithInline(1, " c"), 2) }, "a = [\n    1, # c\n    2,\n]\n")];
        yield return [new CommentedTreeKat("an element of an array of tables", () => new() { ["a"] = new TomlArray(WithInline(new TomlObject(), " c")) }, "[[a]] # c\n")];
        yield return [new CommentedTreeKat("an array of tables, which has no line of its own", () => new() { ["a"] = WithInline(WithLeading(new TomlArray(new TomlObject()), " l"), " c") }, "# l\n# c\n[[a]]\n")];
        yield return [new CommentedTreeKat("a root table, which has no line of its own", () => WithInline(WithLeading(new TomlObject { ["a"] = 1 }, " l"), " c"), "# l\n# c\n\na = 1\n")];
        yield return [new CommentedTreeKat("a value of a table in an array, which has no line of its own", () => new() { ["a"] = new TomlArray(1, new TomlObject { ["k"] = WithInline(2, " c") }) }, "a = [\n    1,\n    # c\n    { k = 2 },\n]\n")];
    }

    /// <summary>
    /// Verifies that a tree writes inline comments where they belong, and that its clone writes the same.
    /// </summary>
    /// <param name="kat">The tree and its text.</param>
    [TestMethod]
    [DynamicData(nameof(GetInlineCommentTrees), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void InlineComment_WhenSetOnAnyNode_ShouldBeWrittenInPlace(CommentedTreeKat kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        TomlObject tree = kat.Create();

        Assert.AreEqual(kat.Expected, tree.ToString());
        Assert.AreEqual(kat.Expected, tree.DeepClone().ToString());
    }

    /// <summary>
    /// Verifies that a node of each kind has no inline comment until it is given one, keeps the one it is given with its
    /// value, and gives it up when it is set to <see langword="null" />.
    /// </summary>
    [TestMethod]
    public void InlineComment_WhenSetAndCleared_ShouldReturnWhatWasSet()
    {
        foreach (TomlNode node in new TomlNode[] { "text", 1, new TomlObject(), new TomlArray() })
        {
            Assert.IsNull(node.InlineComment);

            string value = node.ToString();
            node.InlineComment = " c";
            Assert.AreEqual(" c", node.InlineComment);

            node.InlineComment = null;
            Assert.IsNull(node.InlineComment);
            Assert.AreEqual(value, node.ToString());
        }
    }

    /// <summary>
    /// Verifies that text that cannot end a line as a comment is rejected and leaves the comment as it was.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("a\nb", DisplayName = "line feed")]
    [DataRow("a\rb", DisplayName = "carriage return")]
    [DataRow("a\u0000b", DisplayName = "null")]
    [DataRow("a\u007fb", DisplayName = "delete")]
    public void InlineComment_WhenTextCannotEndALine_ShouldThrowArgumentException(string text)
    {
        TomlNode node = 1;
        node.InlineComment = " kept";

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            node.InlineComment = text;
        });

        Assert.AreEqual("value", exception.ParamName);
        Assert.AreEqual(" kept", node.InlineComment);
    }
}
