// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.MaxInlineTableWidth.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Assertions;
using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Gets the documents whose tables a limit writes inline, or leaves as they are, and their text.
    /// </summary>
    /// <value>One row per case.</value>
    public static IEnumerable<object[]> MaxInlineTableWidthRows
    {
        get
        {
            var twenty = new TomlLayout { MaxInlineTableWidth = 20 };
            var wide = new TomlLayout { MaxInlineTableWidth = 1000 };
            yield return [new LayoutRow("a table as wide as the limit", twenty, "[a]\nb = 1\nc = 2", "a = { b = 1, c = 2 }\n")];
            yield return [new LayoutRow("a table one character wider than the limit", twenty, "[a]\nb = 1\nc = 22", "[a]\nb = 1\nc = 22\n")];
            yield return [new LayoutRow("a table as wide as the limit in characters and wider in bytes", twenty, "[a]\nbc = 'ééééé'", "a = { bc = \"ééééé\" }\n")];
            yield return [new LayoutRow("empty tables", new TomlLayout { MaxInlineTableWidth = 6 }, "[a]\n[b]\n[bc]", "a = {}\nb = {}\n\n[bc]\n")];
            yield return [new LayoutRow("quoted keys", wide, "['a.b'.'c]'.'d\"']\n'e.' = 1", "\"a.b\" = { \"c]\" = { \"d\\\"\" = { \"e.\" = 1 } } }\n")];
            yield return [new LayoutRow("tables within a table, all of which fit", wide, "[a]\nb = 1\n[a.c]\nd = 2\n[a.c.e]\n[a.f]\ng = 3", "a = { b = 1, c = { d = 2, e = {} }, f = { g = 3 } }\n")];
            yield return [new LayoutRow(
                "tables within a table that does not fit",
                twenty,
                """
                a = 1
                [b]
                c = "0123456789"
                [b.d]
                e = 2
                [b.f]
                g = "0123456789"
                [b.f.h]
                i = 3
                [b.j]
                k = 4
                [l]
                m = 5
                """,
                """
                a = 1
                l = { m = 5 }

                [b]
                c = "0123456789"
                d = { e = 2 }
                j = { k = 4 }

                [b.f]
                g = "0123456789"
                h = { i = 3 }

                """)];
            yield return [new LayoutRow(
                "an array of tables and the tables around it",
                wide,
                """
                [a]
                b = 1
                [a.c]
                d = 2
                [[a.e]]
                f = 3
                [a.e.g]
                h = 4
                [[a.e]]
                """,
                """
                [a]
                b = 1
                c = { d = 2 }

                [[a.e]]
                f = 3
                g = { h = 4 }

                [[a.e]]

                """)];
            yield return [new LayoutRow(
                "comments, which keep a table and those around it in sections",
                wide,
                """
                [a.b]
                c = 1 # note
                [a.d]
                e = 2
                # of f
                [f]
                [g] # after [g]
                [h]
                i = 3
                # end of h
                """,
                """
                [a]
                d = { e = 2 }

                [a.b]
                c = 1 # note

                # of f
                [f]

                [g] # after [g]

                [h]
                i = 3
                # end of h

                """)];
            yield return [new LayoutRow("strings that hold a number sign, a bracket or a line feed", wide, "[a]\nb = '#'\nc = ']}'\nd = \"\\n\"", "a = { b = \"#\", c = \"]}\", d = \"\\n\" }\n")];
            yield return [new LayoutRow(
                "a table that comes to follow the comments above the document",
                wide,
                "# top\n\n[a]\nb = 1\n[c]\nd = 2",
                "# top\n\na = { b = 1 }\nc = { d = 2 }\n")];
            yield return [new LayoutRow(
                "indentation, which counts",
                new TomlLayout { MaxInlineTableWidth = 20, IndentSize = 2 },
                """
                [a]
                b = "0123456789"
                [a.c]
                d = 1
                e = 2
                [a.f]
                g = "0123456789"
                [a.f.h]
                i = 1
                j = 2
                [a.f.k]
                l = 1
                """,
                """
                [a]
                b = "0123456789"
                c = { d = 1, e = 2 }

                  [a.f]
                  g = "0123456789"
                  k = { l = 1 }

                    [a.f.h]
                    i = 1
                    j = 2

                """)];
            yield return [new LayoutRow(
                "an array of the table that is broken up only where the table keeps its section",
                new TomlLayout { MaxInlineTableWidth = 21, MaxArrayWidth = 10 },
                """
                [a]
                b = [1, 2, 3]
                [c]
                d = [1, 2, 3, 4, 5]
                """,
                """
                a = { b = [1, 2, 3] }

                [c]
                d = [
                    1,
                    2,
                    3,
                    4,
                    5,
                ]

                """)];
            yield return [new LayoutRow("literal strings", wide with { LiteralStrings = true }, "[a]\nb = 'c\\d'\n['e\"'.f]\ng = 'h\\'", "a = { b = 'c\\d' }\n\"e\\\"\" = { f = { g = 'h\\' } }\n")];
        }
    }

    /// <summary>
    /// Verifies that a table that fits within the limit is written inline among the lines of the table that holds it,
    /// and that one that does not, or that an inline table cannot hold, keeps its section.
    /// </summary>
    /// <param name="row">The document, the layout and the text.</param>
    [TestMethod]
    [DynamicData(nameof(MaxInlineTableWidthRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void MaxInlineTableWidth_WhenSet_ShouldWriteTablesThatFitInline(LayoutRow row) =>
        AssertWrites(row);

    /// <summary>
    /// Verifies that a document with more sections than the first buffer for them holds is laid out whole.
    /// </summary>
    [TestMethod]
    public void MaxInlineTableWidth_WhenDocumentHoldsManyTables_ShouldWriteEveryOneInline()
    {
        string toml = string.Concat(Enumerable.Range(0, 1000).Select(i => $"[t{i}]\nv = {i}\n\n"));
        string expected = string.Concat(Enumerable.Range(0, 1000).Select(i => $"t{i} = {{ v = {i} }}\n"));

        Assert.AreEqual(expected, Write(toml, new TomlLayout { MaxInlineTableWidth = 80 }));
    }

    /// <summary>
    /// Verifies that a negative limit is rejected.
    /// </summary>
    [TestMethod]
    public void MaxInlineTableWidth_WhenNegative_ShouldThrowArgumentOutOfRangeException() =>
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentOutOfRangeException>(() => { _ = new TomlLayout { MaxInlineTableWidth = -1 }; }, "value");
}
