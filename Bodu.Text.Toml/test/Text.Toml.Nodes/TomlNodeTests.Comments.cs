// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.Comments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Contains the tests for what editing, copying and comparing a node tree do with its comments.
/// </summary>
public sealed partial class TomlNodeTests
{
    /// <summary>
    /// Verifies that a clone has the comments of every node, and that changing them leaves the original's alone.
    /// </summary>
    [TestMethod]
    public void DeepClone_WhenNodesHaveComments_ShouldCopyThem()
    {
        const string Toml = "# top\n\n# a\na = [\n    1, # one\n    # end\n]\n\n# t\n[t] # u\nk = 1\n# tail\n";
        TomlObject root = ParseWithComments(Toml);

        TomlObject clone = root.DeepClone().AsObject();
        Assert.AreEqual(Toml, clone.ToString());

        clone.LeadingComments.Clear();
        clone["a"]!.LeadingComments[0] = " changed";
        clone["a"]!.AsArray().TrailingComments.Add(" added");
        clone["t"]!.InlineComment = null;

        Assert.AreEqual(Toml, root.ToString());
        Assert.AreEqual("# changed\na = [\n    1, # one\n    # end\n    # added\n]\n\n# t\n[t]\nk = 1\n# tail\n", clone.ToString());
    }

    /// <summary>
    /// Verifies that two trees that differ only in their comments are equal.
    /// </summary>
    [TestMethod]
    public void DeepEquals_WhenOnlyCommentsDiffer_ShouldReturnTrue()
    {
        TomlObject commented = ParseWithComments("# a\na = \"x\" # b\n[t]\n# c\n");
        TomlObject plain = ParseWithComments("a = \"x\"\n[t]\n");

        Assert.IsTrue(TomlNode.DeepEquals(commented, plain));
        Assert.IsTrue(TomlNode.DeepEquals(commented["a"], plain["a"]));
    }

    /// <summary>
    /// Verifies that a new value for a key or an array element takes over the comments above and after the old one, which
    /// keeps its own copy.
    /// </summary>
    [TestMethod]
    public void Indexer_WhenCommentedValueIsReplaced_ShouldKeepTheComments()
    {
        TomlObject root = ParseWithComments("# port\nport = 80 # http\nhosts = [\n    # first\n    \"a\", # one\n]\n");
        TomlNode replaced = root["port"]!;

        root["port"] = 8080;
        root["hosts"]![0] = "b";

        Assert.AreEqual("# port\nport = 8080 # http\nhosts = [\n    # first\n    \"b\", # one\n]\n", root.ToString());

        replaced.LeadingComments.Clear();
        Assert.HasCount(1, root["port"]!.LeadingComments);
        Assert.AreEqual(" http", replaced.InlineComment);
    }

    /// <summary>
    /// Verifies that a new value that has a comment of its own takes over none.
    /// </summary>
    [TestMethod]
    public void Indexer_WhenNewValueHasAComment_ShouldKeepTheNewValuesComment()
    {
        TomlObject root = ParseWithComments("# old\na = 1 # old\n");

        root["a"] = WithInline(2, " new");

        Assert.AreEqual("a = 2 # new\n", root.ToString());
    }

    /// <summary>
    /// Verifies that a table that replaces a commented value takes over the comments around the value, and a value that
    /// replaces a table those around its header but not those at its end.
    /// </summary>
    [TestMethod]
    public void Indexer_WhenReplacementIsAnotherKindOfNode_ShouldKeepTheCommentsAroundIt()
    {
        TomlObject root = ParseWithComments("# a\na = 1 # b\n\n# t\n[t] # u\nk = 1\n# tail\n");

        TomlNode table = root["t"]!;
        root["t"] = 2;
        root["a"] = table.DeepClone();

        Assert.AreEqual("# t\nt = 2 # u\n\n# t\n[a] # u\nk = 1\n# tail\n", root.ToString());

        root["a"] = new TomlObject();
        Assert.AreEqual("# t\nt = 2 # u\n\n# t\n[a] # u\n", root.ToString());
    }

    /// <summary>
    /// Verifies that a node takes its comments with it to another container, and a removed one leaves none behind.
    /// </summary>
    [TestMethod]
    public void Remove_WhenNodeHasComments_ShouldTakeThemAlong()
    {
        TomlObject root = ParseWithComments("# a\na = 1 # b\nc = 2\n");
        TomlNode node = root["a"]!;

        Assert.IsTrue(root.AsObject().Remove("a"));
        Assert.AreEqual("c = 2\n", root.ToString());

        root["d"] = node;
        Assert.AreEqual("c = 2\n# a\nd = 1 # b\n", root.ToString());
    }

    /// <summary>
    /// Verifies that the text of a value holds none of its comments, and that of an array those inside it.
    /// </summary>
    [TestMethod]
    public void ToString_WhenNodeHasComments_ShouldRenderThoseInsideIt()
    {
        TomlObject root = ParseWithComments("# a\na = \"x\" # b\n# c\nc = [\n    1, # d\n] # e\n");

        Assert.AreEqual("x", root["a"]!.ToString());
        Assert.AreEqual("[\n    1, # d\n]", root["c"]!.ToString());
        Assert.AreEqual("[{ a = 1 }]", WithInline(WithLeading(new TomlArray(new TomlObject { ["a"] = 1 }), " l"), " i").ToString());
    }

    /// <summary>
    /// Verifies that an element added to an array that ends with a comment is written before the comment.
    /// </summary>
    [TestMethod]
    public void Add_WhenArrayEndsWithAComment_ShouldWriteTheElementBeforeIt()
    {
        TomlObject root = ParseWithComments("a = [\n    1, # one\n    # end\n]\n");

        root["a"]!.AsArray().Add(2);
        root["a"]!.AsArray().Insert(0, 0);

        Assert.AreEqual("a = [\n    0,\n    1, # one\n    2,\n    # end\n]\n", root.ToString());
    }

    /// <summary>
    /// Adds comments above a node.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="comments">The comments.</param>
    /// <typeparam name="T">The type of the node.</typeparam>
    /// <returns>The node.</returns>
    private static T WithLeading<T>(T node, params string[] comments)
        where T : TomlNode
    {
        foreach (string comment in comments)
            node.LeadingComments.Add(comment);

        return node;
    }

    /// <summary>
    /// Adds comments above a value.
    /// </summary>
    /// <param name="node">The value.</param>
    /// <param name="comments">The comments.</param>
    /// <returns>The value.</returns>
    private static TomlNode WithLeading(TomlNode node, params string[] comments) =>
        WithLeading<TomlNode>(node, comments);

    /// <summary>
    /// Gives a node an inline comment.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="comment">The comment.</param>
    /// <typeparam name="T">The type of the node.</typeparam>
    /// <returns>The node.</returns>
    private static T WithInline<T>(T node, string comment)
        where T : TomlNode
    {
        node.InlineComment = comment;
        return node;
    }

    /// <summary>
    /// Gives a value an inline comment.
    /// </summary>
    /// <param name="node">The value.</param>
    /// <param name="comment">The comment.</param>
    /// <returns>The value.</returns>
    private static TomlNode WithInline(TomlNode node, string comment) =>
        WithInline<TomlNode>(node, comment);
}
