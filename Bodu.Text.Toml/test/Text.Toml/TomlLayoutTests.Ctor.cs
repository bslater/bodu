// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.Ctor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>
    /// Verifies that a new layout has the settings of the normalized one.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenNothingIsSet_ShouldDescribeTheNormalizedLayout()
    {
        var layout = new TomlLayout();

        Assert.AreEqual(0, layout.IndentSize);
        Assert.AreEqual(0, layout.MaxArrayWidth);
        Assert.AreEqual(0, layout.MaxInlineTableWidth);
        Assert.IsFalse(layout.LiteralStrings);
        Assert.IsFalse(layout.MultiLineStrings);
        Assert.AreEqual("\n", layout.NewLine);
    }

    /// <summary>
    /// Verifies that two layouts with the same settings are equal, and that a copy with another setting is not.
    /// </summary>
    [TestMethod]
    public void Equals_WhenSettingsMatch_ShouldReturnTrue()
    {
        var layout = new TomlLayout { IndentSize = 2, MaxArrayWidth = 80 };

        Assert.AreEqual(new TomlLayout { IndentSize = 2, MaxArrayWidth = 80 }, layout);
        Assert.AreNotEqual(layout with { NewLine = "\r\n" }, layout);
    }
}
