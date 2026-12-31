// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTextStylerTests.WriteValues.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Writer;

public sealed partial class TomlTextStylerTests
{
    /// <summary>
    /// Verifies that a part of a line is rewritten wherever it starts and ends between two values.
    /// </summary>
    /// <param name="text">The part.</param>
    /// <param name="expected">Its text when integers are octal and strings literals.</param>
    [TestMethod]
    [DataRow("8", "0o10", DisplayName = "one value")]
    [DataRow("8, \"it's\", \"a\\\\b\"", "0o10, \"it's\", 'a\\b'", DisplayName = "elements")]
    [DataRow("[8], { a = 8 }", "[0o10], { a = 0o10 }", DisplayName = "containers")]
    [DataRow(", \"8\" = 8 }]", ", \"8\" = 0o10 }]", DisplayName = "the end of an inline table")]
    [DataRow("-8, 0, 1.0", "-8, 0o0, 1.0", DisplayName = "numbers")]
    [DataRow("8 # 8", "0o10 # 8", DisplayName = "comment")]
    [DataRow("", "", DisplayName = "nothing")]
    public void WriteValues_WhenPartHoldsValues_ShouldRewriteOnlyThose(string text, string expected) =>
        Assert.AreEqual(expected, GetText(target => TomlTextStyler.WriteValues(target, System.Text.Encoding.UTF8.GetBytes(text), TomlIntegerFormat.Octal, TomlStringStyle.Literal)));
}
