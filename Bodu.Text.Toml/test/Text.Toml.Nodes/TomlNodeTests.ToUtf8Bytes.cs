// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.ToUtf8Bytes.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml.Nodes;

public partial class TomlNodeTests
{
    /// <summary>
    /// Verifies that a node tree is written in the layout of the options.
    /// </summary>
    [TestMethod]
    public void ToUtf8Bytes_WhenOptionsHaveALayout_ShouldWriteTheTreeInIt()
    {
        var tree = new TomlObject { ["a"] = new TomlObject { ["b"] = 1L, ["c"] = new TomlObject { ["d"] = 2L } } };

        Assert.AreEqual("[a]\nb = 1\n\n  [a.c]\n  d = 2\n", Encoding.UTF8.GetString(tree.ToUtf8Bytes(new TomlWriterOptions { Layout = new TomlLayout { IndentSize = 2 } })));
        Assert.AreEqual("[a]\nb = 1\n\n[a.c]\nd = 2\n", Encoding.UTF8.GetString(tree.ToUtf8Bytes(default)));
        Assert.AreEqual("[a]\nb = 1\n\n[a.c]\nd = 2\n", Encoding.UTF8.GetString(tree.ToUtf8Bytes()));
    }

    /// <summary>
    /// Verifies that a node tree nested deeper than the options allow is rejected.
    /// </summary>
    [TestMethod]
    public void ToUtf8Bytes_WhenTreeIsDeeperThanTheOptionsAllow_ShouldThrowTomlSerializationException()
    {
        var tree = new TomlObject { ["a"] = new TomlObject { ["b"] = new TomlObject() } };

        _ = tree.ToUtf8Bytes(new TomlWriterOptions { MaxDepth = 3 });
        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = tree.ToUtf8Bytes(new TomlWriterOptions { MaxDepth = 2 });
        });
    }
}
