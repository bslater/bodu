// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTestCorpusTests.Layout.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Text.Toml;

/// <summary>
/// Holds every layout to the corpus's documents, plain and with a comment on every line that can hold one.
/// </summary>
public sealed partial class TomlTestCorpusTests
{
    /// <summary>
    /// Verifies that every valid v1.0.0 corpus document keeps its values and comments in every layout, and is written
    /// back unchanged from the text a layout gives it.
    /// </summary>
    /// <param name="kat">The corpus case under test.</param>
    [TestMethod]
    [DynamicData(nameof(ValidCasesV10), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    [TestCategory("Regression")]
    public void Write_WhenACorpusDocumentHasALayout_ForV10_ShouldLoseNothing(CorpusKat kat) =>
        AssertSurvivesEveryLayout(kat);

    /// <summary>
    /// Verifies that every valid v1.1.0 corpus document keeps its values and comments in every layout, and is written
    /// back unchanged from the text a layout gives it.
    /// </summary>
    /// <param name="kat">The corpus case under test.</param>
    [TestMethod]
    [DynamicData(nameof(ValidCasesV11), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    [TestCategory("Regression")]
    public void Write_WhenACorpusDocumentHasALayout_ForV11_ShouldLoseNothing(CorpusKat kat) =>
        AssertSurvivesEveryLayout(kat);

    /// <summary>
    /// Asserts that a corpus document, plain and with comments at the ends of its lines, on lines of their own, or
    /// both, survives every layout.
    /// </summary>
    /// <param name="kat">The corpus case under test.</param>
    private static void AssertSurvivesEveryLayout(CorpusKat kat)
    {
        byte[] toml = File.ReadAllBytes(Path.Combine(CorpusRoot, kat.RelativePath));
        TomlLayoutTests.AssertSurvivesEveryLayout(toml, kat.RelativePath, kat.SpecVersion);
        foreach ((string inline, string own) in new[] { (" # {0} \"\"\"", string.Empty), (string.Empty, "# {0} '\n\n"), (" # [{0}]", "\n# ] {0} = '''\n") })
            TomlLayoutTests.AssertSurvivesEveryLayout(CommentEveryLine(toml, kat.SpecVersion, inline, own), $"{kat.RelativePath}, '{inline}' and '{own}'", kat.SpecVersion);
    }
}
