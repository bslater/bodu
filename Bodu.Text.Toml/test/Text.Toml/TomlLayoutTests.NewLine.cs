// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.NewLine.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Assertions;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Verifies that every line of a document ends with the line break asked for, except those within a string, which
    /// are a part of its value.
    /// </summary>
    [TestMethod]
    public void NewLine_WhenCarriageReturnAndLineFeed_ShouldEndEveryLineOfTheDocumentWithIt()
    {
        const string Toml = """
            # top

            a = 1 # after
            b = [
                # of 2
                2,
            ]
            c = [3, 4444444444444444]
            d = "e\nf"
            g = "\\"
            [h.i]
            j = 5
            [h.k]
            l = 6
            [[m]]
            """;
        const string Expected = """
            # top

            a = 1 # after
            b = [
              # of 2
              2,
            ]
            c = [
              3,
              4444444444444444,
            ]
            d = ~
            e|f~
            g = '\'
            h = { i = { j = 5 }, k = { l = 6 } }

            [[m]]

            """;
        var layout = new TomlLayout { IndentSize = 2, MaxArrayWidth = 20, MaxInlineTableWidth = 40, LiteralStrings = true, MultiLineStrings = true, NewLine = "\r\n" };

        string written = Write(Toml, layout);

        Assert.AreEqual(Expected.Replace("~", "\"\"\"", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal).Replace('|', '\n'), written);
        Assert.AreEqual(written, Write(written, layout));
    }

    /// <summary>
    /// Verifies that the line break alone can be changed.
    /// </summary>
    [TestMethod]
    public void NewLine_WhenNothingElseIsSet_ShouldChangeOnlyTheLineBreaks()
    {
        const string Toml = "a = 1\n\n[b]\nc = \"d\\ne\"\n\n[[f]]\n";

        Assert.AreEqual(Toml.Replace("\n", "\r\n", StringComparison.Ordinal), Write(Toml, new TomlLayout { NewLine = "\r\n" }));
    }

    /// <summary>
    /// Verifies that text that is not one of TOML's line breaks is rejected.
    /// </summary>
    /// <param name="value">The text.</param>
    [TestMethod]
    [DataRow("")]
    [DataRow("\r")]
    [DataRow("\n\r")]
    [DataRow("\n\n")]
    public void NewLine_WhenNotALineBreak_ShouldThrowArgumentOutOfRangeException(string value) =>
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentOutOfRangeException>(() => { _ = new TomlLayout { NewLine = value }; }, nameof(value));

    /// <summary>
    /// Verifies that <see langword="null" /> is rejected.
    /// </summary>
    [TestMethod]
    public void NewLine_WhenNull_ShouldThrowArgumentNullException() =>
        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentNullException>(() => { _ = new TomlLayout { NewLine = null! }; }, "value");
}
