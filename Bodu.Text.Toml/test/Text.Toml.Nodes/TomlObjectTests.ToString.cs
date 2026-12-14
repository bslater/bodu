// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObjectTests.ToString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies <see cref="TomlObject.ToString" />, which renders a table as the document it writes, and throws, as its
/// documentation states, for a table that has no TOML text (bslater/bodu#1419).
/// </summary>
public partial class TomlObjectTests
{
    /// <summary>
    /// Verifies that a table renders as the document <see cref="TomlNode.ToUtf8Bytes" /> writes for it.
    /// </summary>
    [TestMethod]
    public void ToString_WhenTableHoldsMembers_ShouldReturnItsDocumentText()
    {
        var table = new TomlObject { ["a"] = 1, ["b"] = new TomlArray("x") };

        Assert.AreEqual("a = 1\nb = [\"x\"]\n", table.ToString());
    }

    /// <summary>
    /// Verifies that a table holding a <see langword="null" /> member, here inside a nested table, throws
    /// <see cref="TomlSerializationException" />, as its documentation states, because the member has no TOML
    /// representation.
    /// </summary>
    [TestMethod]
    public void ToString_WhenTableHoldsNullMember_ShouldThrowTomlSerializationException()
    {
        var inner = new TomlObject();
        inner["empty"] = null;
        var table = new TomlObject { ["inner"] = inner };

        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = table.ToString();
        });
    }

    /// <summary>
    /// Verifies that a table whose key holds an unpaired surrogate throws <see cref="ArgumentException" />, as its
    /// documentation states, because the key has no UTF-8 encoding.
    /// </summary>
    [TestMethod]
    public void ToString_WhenKeyHoldsUnpairedSurrogate_ShouldThrowArgumentException()
    {
        var table = new TomlObject { ["k\uD800"] = 1 };

        _ = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = table.ToString();
        });
    }
}
