// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.IndentSize.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Assertions;
using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Gets the documents that indentation changes, and their text.
    /// </summary>
    /// <value>One row per case.</value>
    public static IEnumerable<object[]> IndentSizeRows
    {
        get
        {
            var two = new TomlLayout { IndentSize = 2 };
            yield return [new LayoutRow(
                "nested tables",
                two,
                """
                a = 1
                [b]
                c = 2
                [b.d]
                e = 3
                [b.d.f]
                g = 4
                [h]
                i = 5
                """,
                """
                a = 1

                [b]
                c = 2

                  [b.d]
                  e = 3

                    [b.d.f]
                    g = 4

                [h]
                i = 5

                """)];
            yield return [new LayoutRow(
                "arrays of tables",
                two,
                """
                [[a]]
                b = 1
                [a.c]
                d = 2
                [[a.e]]
                [[a.e]]
                f = 3
                [[a]]
                """,
                """
                [[a]]
                b = 1

                  [a.c]
                  d = 2

                  [[a.e]]

                  [[a.e]]
                  f = 3

                [[a]]

                """)];
            yield return [new LayoutRow(
                "keys that hold a dot, a quotation mark or a bracket",
                two,
                """
                ["a.b"."c]d"."e\"."]
                f = 1
                """,
                """
                ["a.b"]

                  ["a.b"."c]d"]

                    ["a.b"."c]d"."e\"."]
                    f = 1

                """)];
            yield return [new LayoutRow(
                "comments",
                two,
                """
                # top

                # of a
                a = 1 # after a

                # of b
                [b] # after b
                # of c
                c = 2
                # end of b

                # of d, first
                # of d, second
                [b.d]
                # of e
                e = 3
                # end of d

                """,
                """
                # top

                # of a
                a = 1 # after a

                # of b
                [b] # after b
                # of c
                c = 2

                  # end of b
                  # of d, first
                  # of d, second
                  [b.d]
                  # of e
                  e = 3
                  # end of d

                """)];
            yield return [new LayoutRow(
                "comments that hold brackets and quotes",
                two,
                """
                [a]

                # [a.b.c.d]
                [a.b] # ] . "
                c = 1 # "
                """,
                """
                [a]

                  # [a.b.c.d]
                  [a.b] # ] . "
                  c = 1 # "

                """)];
            yield return [new LayoutRow(
                "an array that holds comments",
                two,
                """
                [a.b]
                c = [
                    # of 1
                    1, # after 1
                    [
                        2, # after 2
                    ],
                    # end
                ]
                """,
                """
                [a]

                  [a.b]
                  c = [
                    # of 1
                    1, # after 1
                    [
                      2, # after 2
                    ],
                    # end
                  ]

                """)];
        }
    }

    /// <summary>
    /// Verifies that each table and its lines are indented once for each table around it but the outermost, with the
    /// comments above its header.
    /// </summary>
    /// <param name="row">The document, the layout and the text.</param>
    [TestMethod]
    [DynamicData(nameof(IndentSizeRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void IndentSize_WhenSet_ShouldIndentNestedTables(LayoutRow row) =>
        AssertWrites(row);

    /// <summary>
    /// Verifies that an indentation outside the range it can take is rejected.
    /// </summary>
    /// <param name="value">The indentation.</param>
    [TestMethod]
    [DataRow(-1)]
    [DataRow(33)]
    public void IndentSize_WhenOutOfRange_ShouldThrowArgumentOutOfRangeException(int value) =>
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentOutOfRangeException>(() => { _ = new TomlLayout { IndentSize = value }; }, nameof(value));
}
