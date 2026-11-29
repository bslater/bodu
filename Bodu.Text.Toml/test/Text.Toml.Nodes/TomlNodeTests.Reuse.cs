// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlNodeTests.Reuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies the contract of <see cref="TomlNode.Parse(ReadOnlySpan{byte}, TomlNodeOptions)" />'s pooled read: the
/// parse's buffers go back to the pools once the tree is built, so a tree holds nothing of them, and nothing of one
/// parse reaches the next, whether it succeeded, failed, or ran on another thread at the same time.
/// </summary>
public partial class TomlNodeTests
{
    /// <summary>
    /// Verifies that a tree stays whole after later parses have rented the buffers its own parse returned.
    /// </summary>
    [TestMethod]
    public void Parse_WhenLaterParsesReuseTheBuffers_ShouldLeaveTheTreeWhole()
    {
        TomlObject tree = TomlNode.Parse(Encoding.UTF8.GetBytes("a = 1\n\"b\\u00e9\" = [\"x\", { c = 2.5 }]\n[t]\nd = true\n"))!.AsObject();

        for (int i = 0; i < 20; i++)
            _ = TomlNode.Parse("z = 9\ny = [8, 7, 6]\nx.w = 'v'\n"u8);

        Assert.AreEqual(1L, tree["a"]!.GetValue<long>());
        Assert.AreEqual("x", tree["bé"]![0]!.GetValue<string>());
        Assert.AreEqual(2.5, tree["bé"]![1]!["c"]!.GetValue<double>());
        Assert.IsTrue(tree["t"]!["d"]!.GetValue<bool>());
        CollectionAssert.AreEqual(new[] { "a", "bé", "t" }, tree.Keys.ToArray());
    }

    /// <summary>
    /// Verifies that a parse that fails part of the way through, an ordinary one and one that ignores case, throws as
    /// before, and that the next parse on the thread builds its own tree.
    /// </summary>
    [TestMethod]
    public void Parse_WhenAParseFailsMidway_ShouldLeaveTheNextParseIntact()
    {
        var toml = new StringBuilder();
        for (int i = 0; i < 300; i++)
            toml.Append('k').Append(i).Append(" = ").Append(i).Append('\n');

        byte[] structural = Encoding.UTF8.GetBytes(toml + "k5 = 1\n");
        byte[] collision = Encoding.UTF8.GetBytes(toml + "K7 = 1\n");

        TomlFormatException duplicate = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(structural);
        });
        TomlFormatException caseCollision = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlNode.Parse(collision, new TomlNodeOptions { PropertyNameCaseInsensitive = true });
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlDuplicateKey, duplicate.Message);
        Assert.AreEqual(301, caseCollision.LineNumber);
        Assert.AreEqual(1, caseCollision.ColumnNumber);
        TomlObject next = TomlNode.Parse("only = 1\n"u8)!.AsObject();
        Assert.AreEqual(1, next.Count);
        Assert.AreEqual(1L, next["only"]!.GetValue<long>());
    }

    /// <summary>
    /// Verifies that many threads parsing at once each build exactly their own trees.
    /// </summary>
    [TestMethod]
    public void Parse_WhenManyThreadsParseAtOnce_ShouldBuildEachTree()
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            int count = 1 + (i % 7 * 30);
            var toml = new StringBuilder();
            for (int j = 0; j < count; j++)
                toml.Append("[[r").Append(i).Append("]]\nv = ").Append(j).Append("\n\"n\\u00e9\" = \"s").Append(j).Append("\"\n");

            TomlObject tree = TomlNode.Parse(Encoding.UTF8.GetBytes(toml.ToString()), new TomlNodeOptions { PropertyNameCaseInsensitive = i % 2 == 0 })!.AsObject();
            TomlArray rows = tree["r" + i.ToString(CultureInfo.InvariantCulture)]!.AsArray();
            if (tree.Count != 1 || rows.Count != count)
            {
                failures.Add($"Iteration {i} built {rows.Count} rows, not {count}.");
                return;
            }

            for (int j = 0; j < count; j++)
            {
                if (rows[j]!["v"]!.GetValue<long>() != j || rows[j]!["né"]!.GetValue<string>() != "s" + j.ToString(CultureInfo.InvariantCulture))
                    failures.Add($"Iteration {i} built row {j} wrongly.");
            }
        });

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }
}
