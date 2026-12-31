// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.MultiLineStrings.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Gets the documents whose strings are written on several lines, or stay as they are, and their text.
    /// </summary>
    /// <value>One row per case.</value>
    public static IEnumerable<object[]> MultiLineStringsRows
    {
        get
        {
            var lines = new TomlLayout { MultiLineStrings = true };
            TomlLayout both = lines with { LiteralStrings = true };
            yield return [new LayoutRow("two lines", lines, """a = "b\nc" """, "a = \"\"\"\nb\nc\"\"\"\n")];
            yield return [new LayoutRow("line feeds at both ends", lines, """a = "\nb\n\n" """, "a = \"\"\"\n\nb\n\n\"\"\"\n")];
            yield return [new LayoutRow("a line feed alone", lines, """a = "\n" """, "a = \"\"\"\n\n\"\"\"\n")];
            yield return [new LayoutRow("no line feed", lines, """a = "b\\\t\"" """, """a = "b\\\t\"" """.TrimEnd() + "\n")];
            yield return [new LayoutRow("a carriage return", lines, """a = "b\r\nc" """, """a = "b\r\nc" """.TrimEnd() + "\n")];
            yield return [new LayoutRow("escapes that stay", lines, """a = "\\\n\t\u0001\\n" """, "a = \"\"\"\n\\\\\n\\t\\u0001\\\\n\"\"\"\n")];
            yield return [new LayoutRow(
                "quotation marks, of which one after another or at the end keeps its escape",
                lines,
                """a = "\"b\"\n\"\"\"\"\n\\\"\"c\"" """,
                "a = \"\"\"\n\"b\"\n\"\\\"\\\"\\\"\n\\\\\"\\\"c\\\"\"\"\"\n")];
            yield return [new LayoutRow("a comment after the string", lines, "a = \"b\\nc\" # \"\"\"", "a = \"\"\"\nb\nc\"\"\" # \"\"\"\n")];
            yield return [new LayoutRow("a comment that ends like the start of such a string", lines, "a = 1 # = \"\"\"\nb = 2 # = '''\n# c = \"\"\"", "a = 1 # = \"\"\"\nb = 2 # = '''\n# c = \"\"\"\n")];
            yield return [new LayoutRow("strings that end like the start of such a string", lines, "a = ' = '\nb = ' \"\"\"'\nc = \"\"", "a = \" = \"\nb = \" \\\"\\\"\\\"\"\nc = \"\"\n")];
            yield return [new LayoutRow("an array and an inline table", lines, """a = ["b\nc", { d = "e\nf" }] """, """a = ["b\nc", { d = "e\nf" }]""" + "\n")];
            yield return [new LayoutRow("lines that look like headers, comments and keys", lines, """a = "\n[b]\n# c\nd = 1" """ + "\ne = 2\n[f]\ng = 3", "a = \"\"\"\n\n[b]\n# c\nd = 1\"\"\"\ne = 2\n\n[f]\ng = 3\n")];
            yield return [new LayoutRow("indentation, which the string's own lines do not take", lines with { IndentSize = 2 }, """
                [a.b]
                c = "d\n\ne"
                f = 1
                """, "[a]\n\n  [a.b]\n  c = \"\"\"\nd\n\ne\"\"\"\n  f = 1\n")];
            yield return [new LayoutRow("a table that would otherwise be written inline", lines with { MaxInlineTableWidth = 80 }, """
                [a]
                b = "c\nd"
                [a.e]
                f = 1
                """, "a = { b = \"c\\nd\", e = { f = 1 } }\n")];
            yield return [new LayoutRow("a literal string of two lines", both, """a = "\\b\n\"c\"" """, "a = '''\n\\b\n\"c\"'''\n")];
            yield return [new LayoutRow("nothing that a literal string saves an escape", both, """a = "b\nc" """, "a = \"\"\"\nb\nc\"\"\"\n")];
            yield return [new LayoutRow("an apostrophe within a literal string", both, """a = "\\b's\n''c" """, "a = '''\n\\b's\n''c'''\n")];
            yield return [new LayoutRow("three apostrophes together", both, """a = "\\\n'''b" """, "a = \"\"\"\n\\\\\n'''b\"\"\"\n")];
            yield return [new LayoutRow("an apostrophe at the end", both, """a = "\\\n'" """, "a = \"\"\"\n\\\\\n'\"\"\"\n")];
        }
    }

    /// <summary>
    /// Verifies that a value that holds a line feed is written on several lines, with no more escapes than that form
    /// needs, and that nothing else changes.
    /// </summary>
    /// <param name="row">The document, the layout and the text.</param>
    [TestMethod]
    [DynamicData(nameof(MultiLineStringsRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void MultiLineStrings_WhenSet_ShouldWriteStringsThatHoldLineFeedsOnSeveralLines(LayoutRow row) =>
        AssertWrites(row);
}
