// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.MaxArrayWidth.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Assertions;
using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Gets the documents whose arrays a limit breaks up, or leaves as they are, and their text.
    /// </summary>
    /// <value>One row per case.</value>
    public static IEnumerable<object[]> MaxArrayWidthRows
    {
        get
        {
            var twelve = new TomlLayout { MaxArrayWidth = 12 };
            yield return [new LayoutRow("an array as wide as the limit", twelve, "ab = [1, 22]", "ab = [1, 22]\n")];
            yield return [new LayoutRow(
                "an array one character wider than the limit",
                twelve,
                "ab = [1, 222]",
                """
                ab = [
                    1,
                    222,
                ]

                """)];
            yield return [new LayoutRow("an array whose width is within the limit in characters but not in bytes", twelve, "ab = ['éé']", "ab = [\"éé\"]\n")];
            yield return [new LayoutRow("an array within the limit whose comment is not", twelve, "ab = [1, 22] # note", "ab = [1, 22] # note\n")];
            yield return [new LayoutRow("an empty array", new TomlLayout { MaxArrayWidth = 1 }, "abc = []", "abc = []\n")];
            yield return [new LayoutRow("a string, an integer and an inline table wider than the limit", new TomlLayout { MaxArrayWidth = 1, MaxInlineTableWidth = 40 }, "a = '[1, 2]'\nb = 12345\nc = { d = [1, 2] }", "a = \"[1, 2]\"\nb = 12345\nc = { d = [1, 2] }\n")];
            yield return [new LayoutRow(
                "a comment after an array that is broken up",
                twelve,
                "ab = [1, 222] # ] note",
                """
                ab = [
                    1,
                    222,
                ] # ] note

                """)];
            yield return [new LayoutRow(
                "strings that hold brackets, commas and quotes",
                twelve,
                """
                a = ["], ", "\"", '\\', "[", "{"]
                """,
                """
                a = [
                    "], ",
                    "\"",
                    "\\\\",
                    "[",
                    "{",
                ]

                """)];
            yield return [new LayoutRow(
                "arrays within an array",
                twelve,
                "a = [[1, 2], [], [3, [4, 5]], [[111, 222], 3]]",
                """
                a = [
                    [1, 2],
                    [],
                    [
                        3,
                        [
                            4,
                            5,
                        ],
                    ],
                    [
                        [
                            111,
                            222,
                        ],
                        3,
                    ],
                ]

                """)];
            yield return [new LayoutRow(
                "inline tables within an array",
                twelve,
                "a = [{ b = [1, 2], c = 3 }, 4]",
                """
                a = [
                    { b = [1, 2], c = 3 },
                    4,
                ]

                """)];
            yield return [new LayoutRow(
                "indentation, which counts",
                new TomlLayout { MaxArrayWidth = 12, IndentSize = 2 },
                """
                [a]
                bc = [1, 22]
                [a.d]
                ef = [1, 22]
                """,
                """
                [a]
                bc = [1, 22]

                  [a.d]
                  ef = [
                    1,
                    22,
                  ]

                """)];
            yield return [new LayoutRow(
                "an array within one that holds a comment",
                twelve,
                """
                a = [
                    # note
                    [1, 2],
                    [1, 222],
                    [3, 444], # after
                ]
                """,
                """
                a = [
                    # note
                    [1, 2],
                    [
                        1,
                        222,
                    ],
                    [
                        3,
                        444,
                    ], # after
                ]

                """)];
        }
    }

    /// <summary>
    /// Verifies that an array whose line would be wider than the limit is written with one element to a line, and every
    /// other line as it was.
    /// </summary>
    /// <param name="row">The document, the layout and the text.</param>
    [TestMethod]
    [DynamicData(nameof(MaxArrayWidthRows), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    public void MaxArrayWidth_WhenSet_ShouldBreakUpWiderArrays(LayoutRow row) =>
        AssertWrites(row);

    /// <summary>
    /// Verifies that a negative limit is rejected.
    /// </summary>
    [TestMethod]
    public void MaxArrayWidth_WhenNegative_ShouldThrowArgumentOutOfRangeException() =>
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentOutOfRangeException>(() => { _ = new TomlLayout { MaxArrayWidth = -1 }; }, "value");
}
