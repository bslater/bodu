// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlLayoutTests.RoundTrip.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Nodes;

namespace Bodu.Text.Toml;

public sealed partial class TomlLayoutTests
{
    /// <summary>The number of random documents each layout is held to in every run.</summary>
    private const int RandomDocumentCount = 300;

    /// <summary>The number of random documents each layout is held to in the Regression tier.</summary>
    private const int RegressionRandomDocumentCount = 10_000;

    /// <summary>
    /// Layouts that between them set every option, alone and together, at limits that break up or write inline some of
    /// a document, most of it, or all of it.
    /// </summary>
    private static readonly TomlLayout[] s_layouts =
    [
        new() { IndentSize = 2 },
        new() { NewLine = "\r\n" },
        new() { MaxArrayWidth = 1 },
        new() { MaxArrayWidth = 24, IndentSize = 3 },
        new() { MaxInlineTableWidth = 40 },
        new() { MaxInlineTableWidth = int.MaxValue },
        new() { LiteralStrings = true },
        new() { MultiLineStrings = true },
        new() { LiteralStrings = true, MultiLineStrings = true, MaxInlineTableWidth = 60, IndentSize = 1 },
        new() { IndentSize = 4, MaxArrayWidth = 30, MaxInlineTableWidth = 100, LiteralStrings = true, MultiLineStrings = true, NewLine = "\r\n" },
    ];

    /// <summary>
    /// Verifies that seeded random documents with comments keep every value and comment in every layout, and are written
    /// back unchanged from the text a layout gives them.
    /// </summary>
    [TestMethod]
    public void Write_WhenRandomDocumentHasALayout_ShouldLoseNothing() =>
        AssertRandomDocumentsSurvive(0, RandomDocumentCount);

    /// <summary>
    /// Verifies that many more seeded random documents with comments keep every value and comment in every layout, and
    /// are written back unchanged from the text a layout gives them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Write_WhenManyRandomDocumentsHaveALayout_ShouldLoseNothing() =>
        AssertRandomDocumentsSurvive(RandomDocumentCount, RegressionRandomDocumentCount);

    /// <summary>
    /// Asserts that a document keeps every value and comment in every layout, that writing it again changes nothing, and
    /// that a layout with every option at its default gives the text a writer without one gives.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="context">What identifies the document when an assertion fails.</param>
    /// <param name="version">The TOML version of the document.</param>
    internal static void AssertSurvivesEveryLayout(byte[] toml, string context, TomlSpecVersion version = TomlSpecVersion.V1_0)
    {
        byte[] normalized = Write(toml, layout: null, version);
        CollectionAssert.AreEqual(normalized, Write(toml, new TomlLayout(), version), $"{context}: a layout with nothing set changes the text.");

        TomlNode? expected = TomlNode.Parse(normalized);
        List<string> comments = Utf8TomlWriterTests.ReadComments(normalized);
        foreach (TomlLayout layout in s_layouts)
        {
            byte[] written = Write(toml, layout, version);
            string message = $"{context}, {layout}: wrote {Encoding.UTF8.GetString(written)} for {Encoding.UTF8.GetString(normalized)}";

            Assert.IsTrue(TomlNode.DeepEquals(expected, TomlNode.Parse(written)), message);
            CollectionAssert.AreEquivalent(comments, Utf8TomlWriterTests.ReadComments(written), message);
            Assert.AreEqual(Encoding.UTF8.GetString(written), Encoding.UTF8.GetString(Write(written, layout)), message);
        }
    }

    /// <summary>
    /// Asserts that seeded random documents survive every layout.
    /// </summary>
    /// <param name="firstSeed">The first seed.</param>
    /// <param name="count">The number of documents.</param>
    private static void AssertRandomDocumentsSurvive(int firstSeed, int count)
    {
        int documents = 0;
        for (int seed = firstSeed; seed < firstSeed + count; seed++)
        {
            byte[] document = Utf8TomlWriterTests.CreateRandomCommentedDocument(seed, []);
            if (document.Length == 0)
                continue;

            documents++;
            AssertSurvivesEveryLayout(document, $"Seed {seed}");
        }

        Assert.IsGreaterThan(count / 4, documents, "Too few of the random operations complete a document.");
    }
}
