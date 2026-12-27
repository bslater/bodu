// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.LiteralStrings.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Gets the documents whose strings are written as literal strings, or stay as they are, and their text.
    /// </summary>
    /// <value>One row per case.</value>
    public static IEnumerable<object[]> LiteralStringsRows
    {
        get
        {
            var literal = new TomlLayout { LiteralStrings = true };
            yield return [new LayoutRow("a backslash", literal, """a = "C:\\temp\\" """, """a = 'C:\temp\'""" + "\n")];
            yield return [new LayoutRow("a quotation mark", literal, """a = "say \"hi\"" """, """a = 'say "hi"'""" + "\n")];
            yield return [new LayoutRow("a tab beside a backslash", literal, """a = "\\\t" """, "a = '\\\t'\n")];
            yield return [new LayoutRow("nothing that needs an escape", literal, "a = 'b'\nc = ''", "a = \"b\"\nc = \"\"\n")];
            yield return [new LayoutRow("a tab alone", literal, """a = "b\tc" """, """a = "b\tc" """.TrimEnd() + "\n")];
            yield return [new LayoutRow("an apostrophe", literal, """a = "it's \\" """, """a = "it's \\" """.TrimEnd() + "\n")];
            yield return [new LayoutRow("a line feed or a control character", literal, """a = "\\\n" """ + "\n" + """b = "\\\u0001" """, """a = "\\\n" """.TrimEnd() + "\n" + """b = "\\\u0001" """.TrimEnd() + "\n")];
            yield return [new LayoutRow("a comment after the string", literal, """a = "\\" # "\\" 'b' """, """a = '\' # "\\" 'b' """ + "\n")];
            yield return [new LayoutRow("a comment that holds quotes and backslashes, after a value that is not a string", literal, """a = 1 # "\\" it's """, """a = 1 # "\\" it's """ + "\n")];
            yield return [new LayoutRow("a key, which keeps its quotation marks", literal, "'a\\b' = 'c\\d'", "\"a\\\\b\" = 'c\\d'\n")];
            yield return [new LayoutRow("arrays and inline tables, whose keys keep theirs", literal, """a = ['\', "'", { 'b\' = '\', c = ['"'] }] """, """a = ['\', "'", { "b\\" = '\', c = ['"'] }]""" + "\n")];
            yield return [new LayoutRow(
                "an array that is broken up",
                literal with { MaxArrayWidth = 10 },
                "a = ['\\\\\\\\\\\\', ['\"\"\"\"', \"]\"]]",
                "a = [\n    '\\\\\\\\\\\\',\n    [\n        '\"\"\"\"',\n        \"]\",\n    ],\n]\n")];
            yield return [new LayoutRow(
                "an array that holds comments",
                literal,
                """
                a = [
                    '\', # "\\"
                    # "\\"
                    "b", # '\
                ]
                """,
                """
                a = [
                    '\', # "\\"
                    # "\\"
                    "b", # '\
                ]

                """)];
        }
    }

    /// <summary>
    /// Verifies that a value that holds a backslash or a quotation mark is written between apostrophes when that form
    /// can hold it, and that nothing else changes.
    /// </summary>
    /// <param name="row">The document, the layout and the text.</param>
    [TestMethod]
    [DynamicData(nameof(LiteralStringsRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void LiteralStrings_WhenSet_ShouldWriteStringsThatNeedEscapesBetweenApostrophes(LayoutRow row) =>
        AssertWrites(row);
}
