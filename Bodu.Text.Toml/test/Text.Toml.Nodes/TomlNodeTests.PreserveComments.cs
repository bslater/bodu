// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.PreserveComments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Text;
using Bodu.Test.Kat;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Contains the tests for <see cref="TomlNodeOptions.PreserveComments" />, over a parse and the write that follows it.
/// </summary>
public sealed partial class TomlNodeTests
{
    /// <summary>The number of random documents read back in the default run.</summary>
    private const int RandomCommentedDocuments = 300;

    /// <summary>
    /// Gets documents with comments in every place TOML allows one, with the text their node trees write.
    /// </summary>
    /// <returns>One row per place.</returns>
    public static IEnumerable<object[]> GetCommentedDocuments()
    {
        yield return [new ValidKat<string, string>("above keys", "# one\na = 1\n# two\nb = 2\n", "# one\na = 1\n# two\nb = 2\n")];
        yield return [new ValidKat<string, string>("after values", "a = 1 # one\nb = \"#\" # two\n", "a = 1 # one\nb = \"#\" # two\n")];
        yield return [new ValidKat<string, string>("above and after a table header and its key", "# s\n[s] # t\n# k\nk = 1 # l\n", "# s\n[s] # t\n# k\nk = 1 # l\n")];
        yield return [new ValidKat<string, string>("above and after the headers of an array of tables", "# first\n[[a]] # one\n# k\nk = 1\n\n# second\n[[a]] # two\n", "# first\n[[a]] # one\n# k\nk = 1\n\n# second\n[[a]] # two\n")];
        yield return [new ValidKat<string, string>("in an array", "a = [\n    # one\n    1, # two\n    # three\n    2,\n    # four\n] # five\n", "a = [\n    # one\n    1, # two\n    # three\n    2,\n    # four\n] # five\n")];
        yield return [new ValidKat<string, string>("in an empty array", "a = [ # one\n]\n", "a = [\n    # one\n]\n")];
        yield return [new ValidKat<string, string>("in a nested array", "a = [[1, # one\n2], # two\n3]\n", "a = [\n    [\n        1, # one\n        2,\n    ], # two\n    3,\n]\n")];
        yield return [new ValidKat<string, string>("on both sides of a comma", "a = [1 # one\n, # two\n2]\n", "a = [\n    1, # one\n    # two\n    2,\n]\n")];
        yield return [new ValidKat<string, string>("above a table in an array", "a = [\n  1,\n  # one\n  { k = 2 },\n]\n", "a = [\n    1,\n    # one\n    { k = 2 },\n]\n")];
        yield return [new ValidKat<string, string>("in an array of inline tables, which is written as sections", "a = [\n  # one\n  { k = 1 }, # two\n  # end\n] # three\n", "# three\n# one\n[[a]] # two\nk = 1\n\n# end\n")];
        yield return [new ValidKat<string, string>("above and after an inline table, which is written as a section", "# t\nt = { k = 1 } # u\n", "# t\n[t] # u\nk = 1\n")];
        yield return [new ValidKat<string, string>("in an array in an inline table", "t = { a = [ # one\n  1 # two\n] }\n", "[t]\na = [\n    # one\n    1, # two\n]\n")];
        yield return [new ValidKat<string, string>("above a dotted key, which is written in a section", "# c\na.b = 1 # d\na.c = 2\n", "[a]\n# c\nb = 1 # d\nc = 2\n")];
        yield return [new ValidKat<string, string>("above the header of a table that a header before it implied", "[a.b] # one\n\n# two\n[a]\n", "# two\n[a]\n\n[a.b] # one\n")];
        yield return [new ValidKat<string, string>("at the end of a document of keys", "a = 1\n# end\n", "a = 1\n# end\n")];
        yield return [new ValidKat<string, string>("at the end of a document, after a section", "[s]\nk = 1\n\n# end\n", "[s]\nk = 1\n\n# end\n")];
        yield return [new ValidKat<string, string>("at the end of the last section", "[s]\nk = 1\n# tail\n\n# end\n", "[s]\nk = 1\n# tail\n\n# end\n")];
        yield return [new ValidKat<string, string>("at the end of a section", "[s]\nk = 1\n# port = 80\n\n[t]\n", "[s]\nk = 1\n# port = 80\n\n[t]\n")];
        yield return [new ValidKat<string, string>("in a section that holds nothing else", "[s]\n# k = 1\n\n[t]\n", "[s]\n# k = 1\n\n[t]\n")];
        yield return [new ValidKat<string, string>("at the end of an element of an array of tables", "[[a]]\nk = 1\n# j = 2\n\n[[a]]\n", "[[a]]\nk = 1\n# j = 2\n\n[[a]]\n")];
        yield return [new ValidKat<string, string>("at the end of a section and above the next", "[s]\nk = 1\n# tail\n\n# t\n[t]\n", "[s]\nk = 1\n# tail\n\n# t\n[t]\n")];
        yield return [new ValidKat<string, string>("apart from the sections on both sides", "[s]\nk = 1\n\n# apart\n\n[t]\n", "[s]\nk = 1\n\n# apart\n[t]\n")];
        yield return [new ValidKat<string, string>("apart from a table's last sub-table", "[a.b]\nk = 1\n\n# apart\n\n[c]\n", "[a]\n\n[a.b]\nk = 1\n\n# apart\n\n[c]\n")];
        yield return [new ValidKat<string, string>("apart from an array's last table", "[[a]]\nk = 1\n\n# apart\n\n[b]\n", "[[a]]\nk = 1\n\n# apart\n\n[b]\n")];
        yield return [new ValidKat<string, string>("apart from both an array's last table and the array's table", "[t]\n\n[[t.a]]\nk = 1\n\n# array\n\n# table\n\n[b]\n", "[t]\n\n[[t.a]]\nk = 1\n\n# array\n\n# table\n\n[b]\n")];
        yield return [new ValidKat<string, string>("apart from two tables of one array", "[[a]]\nk = 1\n\n# apart\n\n[[a]]\n", "[[a]]\nk = 1\n\n# apart\n[[a]]\n")];
        yield return [new ValidKat<string, string>("below an inline table, which is written as a section", "[s]\nt = { k = 1 }\n# tail\n\n[u]\n", "[s]\n\n[s.t]\nk = 1\n\n# tail\n\n[u]\n")];
        yield return [new ValidKat<string, string>("at the end of an array of inline tables, above a section", "a = [\n  { k = 1 },\n  # { k = 2 },\n]\n\n[t]\n", "[[a]]\nk = 1\n\n# { k = 2 },\n\n[t]\n")];
        yield return [new ValidKat<string, string>("at the end of a table after its sub-table, and at the end of the document", "[s.t]\n[s]\nk = 1\n# tail\n\n# end\n", "[s]\nk = 1\n\n[s.t]\n\n# tail\n\n# end\n")];
        yield return [new ValidKat<string, string>("at the end of the root's keys, above a section", "a = 1\n# b = 2\n\n[s]\n", "a = 1\n\n# b = 2\n[s]\n")];
        yield return [new ValidKat<string, string>("at the end of a table's keys, above its sub-table", "[s]\na = 1\n# b = 2\n\n[s.t]\n", "[s]\na = 1\n\n# b = 2\n[s.t]\n")];
        yield return [new ValidKat<string, string>("at the end of a section, after an array element's", "[[a]]\n[a.b]\n# tail\n\n[[a]]\n", "[[a]]\n\n[a.b]\n# tail\n\n[[a]]\n")];
        yield return [new ValidKat<string, string>("at the top of a document of keys", "# top\n# more\n\n# a\na = 1\n", "# top\n# more\n\n# a\na = 1\n")];
        yield return [new ValidKat<string, string>("at the top of a document of tables", "# top\n\n[s]\n", "# top\n\n[s]\n")];
        yield return [new ValidKat<string, string>("at the top in two blocks", "# one\n\n# two\n\na = 1\n", "# one\n# two\n\na = 1\n")];
        yield return [new ValidKat<string, string>("at the top, above a line of white space", "# top\n \t\n# a\na = 1\n", "# top\n\n# a\na = 1\n")];
        yield return [new ValidKat<string, string>("in a document that holds nothing else", "# one\n# two\n", "# one\n# two\n")];
        yield return [new ValidKat<string, string>("in a document that holds nothing else, in two blocks", "# one\n\n# two\n", "# one\n# two\n")];
        yield return [new ValidKat<string, string>("with no text", "#\na = 1 #\n", "#\na = 1 #\n")];
        yield return [new ValidKat<string, string>("with non-ASCII text and TOML syntax", "#\té \"] = { #\na = \"\U0001F600\" # \U0001F600\n", "#\té \"] = { #\na = \"\U0001F600\" # \U0001F600\n")];
        yield return [new ValidKat<string, string>("on lines that end in a carriage return and line feed", "# a\r\na = 1 # b\r\n\r\n# c\r\n[t]\r\n", "# a\na = 1 # b\n\n# c\n[t]\n")];
        yield return [new ValidKat<string, string>("after a byte order mark", "\uFEFF# a\n\na = 1\n", "# a\n\na = 1\n")];
        yield return [new ValidKat<string, string>("on an indented line", "  \t# a\n  a = 1\n", "# a\na = 1\n")];
        yield return [new ValidKat<string, string>("on a last line with no line break", "a = 1 # b", "a = 1 # b\n")];
    }

    /// <summary>
    /// Verifies that a parse that preserves comments gives a tree that writes every comment back in its place, and that
    /// the document it writes is written back unchanged.
    /// </summary>
    /// <param name="kat">The document and the text its tree writes.</param>
    [TestMethod]
    [DynamicData(nameof(GetCommentedDocuments), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Parse_WhenCommentsArePreserved_ShouldWriteThemBackInPlace(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        Assert.AreEqual(kat.Expected, ParseWithComments(kat.Input).ToString());
        Assert.AreEqual(kat.Expected, ParseWithComments(kat.Expected).ToString(), "The document written is not written back unchanged.");
    }

    /// <summary>
    /// Gets TOML v1.1.0 documents with comments inside an inline table, with the text their node trees write.
    /// </summary>
    /// <returns>One row per place.</returns>
    public static IEnumerable<object[]> GetCommentedV11Documents()
    {
        yield return [new ValidKat<string, string>("in an inline table, which is written as a section", "t = { # one\n  # two\n  k = 1, # three\n  # four\n} # five\n", "[t] # five\n# one\n# two\nk = 1 # three\n# four\n")];
        yield return [new ValidKat<string, string>("in an inline table in an array", "a = [1, { # one\n  k = 2, # two\n  # three\n}]\n", "a = [\n    1,\n    # one\n    # two\n    # three\n    { k = 2 },\n]\n")];
        yield return [new ValidKat<string, string>("in an empty inline table", "t = {\n  # one\n}\n", "[t]\n# one\n")];
        yield return [new ValidKat<string, string>("in an inline table in an inline table", "t = {\n  # one\n  u = { # two\n    k = 1 # three\n  }\n}\n", "[t]\n\n# one\n[t.u]\n# two\nk = 1 # three\n")];
    }

    /// <summary>
    /// Verifies that a parse under TOML v1.1.0, whose inline tables can hold comments, gives a tree that writes every
    /// comment back, and that the document it writes is written back unchanged.
    /// </summary>
    /// <param name="kat">The document and the text its tree writes.</param>
    [TestMethod]
    [DynamicData(nameof(GetCommentedV11Documents), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Parse_WhenCommentsArePreserved_ForV11_ShouldWriteThemBackInPlace(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        var options = new TomlNodeOptions { SpecVersion = TomlSpecVersion.V1_1, PreserveComments = true };

        Assert.AreEqual(kat.Expected, TomlNode.Parse(Encoding.UTF8.GetBytes(kat.Input), options)!.ToString());
        Assert.AreEqual(kat.Expected, ParseWithComments(kat.Expected).ToString(), "The document written is not written back unchanged.");
    }

    /// <summary>
    /// Verifies that a parse with the default options drops every comment and reads the same values.
    /// </summary>
    /// <param name="kat">The document.</param>
    [TestMethod]
    [DynamicData(nameof(GetCommentedDocuments), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void Parse_WhenCommentsAreNotPreserved_ShouldDropThem(ValidKat<string, string> kat)
    {
        ArgumentNullException.ThrowIfNull(kat);

        TomlNode dropped = TomlNode.Parse(Encoding.UTF8.GetBytes(kat.Input))!;

        Assert.IsEmpty(dropped.LeadingComments);
        Assert.IsTrue(TomlNode.DeepEquals(ParseWithComments(kat.Input), dropped));
        Assert.AreEqual(dropped.ToString(), dropped.DeepClone().ToString());
        Assert.IsFalse(dropped.ToString().Replace("\"#\"", string.Empty, StringComparison.Ordinal).Contains('#', StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies that each comment of a document is given to the node it belongs to.
    /// </summary>
    [TestMethod]
    public void Parse_WhenCommentsArePreserved_ShouldGiveEachNodeItsOwn()
    {
        TomlObject root = ParseWithComments("""
            # file

            # name
            name = 1 # n
            # list
            list = [
              # first
              1, # one
              # rest
            ] # l

            # server
            [server] # s
            port = 2
            # host = 3

            [[items]] # i

            # end
            """);

        TomlArray list = root["list"]!.AsArray();
        TomlObject server = root["server"]!.AsObject();
        TomlArray items = root["items"]!.AsArray();

        CollectionAssert.AreEqual(new[] { " file" }, root.LeadingComments.ToArray());
        CollectionAssert.AreEqual(new[] { " end" }, root.TrailingComments.ToArray());
        CollectionAssert.AreEqual(new[] { " name" }, root["name"]!.LeadingComments.ToArray());
        Assert.AreEqual(" n", root["name"]!.InlineComment);
        CollectionAssert.AreEqual(new[] { " list" }, list.LeadingComments.ToArray());
        Assert.AreEqual(" l", list.InlineComment);
        CollectionAssert.AreEqual(new[] { " rest" }, list.TrailingComments.ToArray());
        CollectionAssert.AreEqual(new[] { " first" }, list[0]!.LeadingComments.ToArray());
        Assert.AreEqual(" one", list[0]!.InlineComment);
        CollectionAssert.AreEqual(new[] { " server" }, server.LeadingComments.ToArray());
        Assert.AreEqual(" s", server.InlineComment);
        CollectionAssert.AreEqual(new[] { " host = 3" }, server.TrailingComments.ToArray());
        Assert.IsEmpty(server["port"]!.LeadingComments);
        Assert.IsNull(server["port"]!.InlineComment);
        Assert.IsEmpty(items.LeadingComments);
        Assert.IsNull(items.InlineComment);
        Assert.AreEqual(" i", items[0]!.InlineComment);
    }

    /// <summary>
    /// Verifies that seeded random documents with comments at random places keep every comment and value through a parse
    /// and a write, and are then written back unchanged.
    /// </summary>
    [TestMethod]
    public void Parse_WhenRandomDocumentsHoldComments_ShouldLoseNone() =>
        AssertRandomCommentsSurvive(0, RandomCommentedDocuments);

    /// <summary>
    /// Verifies, over many more seeded random documents with comments at random places, that every comment and value
    /// survives a parse and a write.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Parse_WhenManyRandomDocumentsHoldComments_ShouldLoseNone() =>
        AssertRandomCommentsSurvive(RandomCommentedDocuments, 10_000);

    /// <summary>
    /// Verifies that nothing but the caller keeps the nodes of a tree alive once it has been read with its comments,
    /// although the read looks the commented ones up in an array it takes from a pool.
    /// </summary>
    [TestMethod]
    public void Parse_WhenCommentsWereKept_ShouldNotKeepTheTreeAlive()
    {
        WeakReference[] nodes = ParseAndTrack();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        CollectionAssert.AreEqual(new[] { false, false, false, false }, Array.ConvertAll(nodes, static node => node.IsAlive));
    }

    /// <summary>
    /// Reads a document with a comment on a value, a table and an array's element, from a method of its own, so that no
    /// local of the caller keeps the tree alive.
    /// </summary>
    /// <returns>Weak references to the root and the three commented nodes.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] ParseAndTrack()
    {
        TomlObject root = ParseWithComments("a = 1 # inline\nb = [\n  # leading\n  2,\n]\n# leading\n[t]\nc = 3\n# last\n");
        return [new WeakReference(root), new WeakReference(root["a"]), new WeakReference(root["b"]![0]), new WeakReference(root["t"])];
    }

    /// <summary>
    /// Asserts that a run of seeded random documents keep their comments and values through a parse and a write.
    /// </summary>
    /// <param name="firstSeed">The first seed.</param>
    /// <param name="count">The number of documents.</param>
    private static void AssertRandomCommentsSurvive(int firstSeed, int count)
    {
        int documents = 0;
        for (int seed = firstSeed; seed < firstSeed + count; seed++)
        {
            var comments = new List<string>();
            byte[] document = Utf8TomlWriterTests.CreateRandomCommentedDocument(seed, comments);
            if (comments.Count == 0)
                continue;

            documents++;
            var options = new TomlNodeOptions { PreserveComments = true };
            TomlNode tree = TomlNode.Parse(document, options)!;
            byte[] written = tree.ToUtf8Bytes();

            CollectionAssert.AreEquivalent(comments, Utf8TomlWriterTests.ReadComments(written), $"Seed {seed}: the comments differ.");
            Assert.IsTrue(TomlNode.DeepEquals(TomlNode.Parse(document), TomlNode.Parse(written)), $"Seed {seed}: the values differ.");
            CollectionAssert.AreEqual(written, TomlNode.Parse(written, options)!.ToUtf8Bytes(), $"Seed {seed}: the document written is not written back unchanged.");
        }

        Assert.IsGreaterThan(count / 10, documents, "Too few of the random documents hold a comment.");
    }

    /// <summary>
    /// Parses a document into a tree that keeps its comments.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <returns>The root table.</returns>
    private static TomlObject ParseWithComments(string toml) =>
        TomlNode.Parse(Encoding.UTF8.GetBytes(toml), new TomlNodeOptions { PreserveComments = true })!.AsObject();
}
