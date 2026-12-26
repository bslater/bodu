// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlTestCorpusTests.Comments.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Test.Kat;
using Bodu.Text.Toml.Nodes;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Holds a node tree that preserves comments to the corpus's documents, with a comment put on every line that can hold
/// one, so that comments stand in every place and next to every spelling the corpus covers.
/// </summary>
public sealed partial class TomlTestCorpusTests
{
    /// <summary>
    /// Verifies that every valid v1.0.0 corpus document, with comments at the ends of its lines, on lines of their own,
    /// or both, keeps every comment and value through a node tree, and that the document it writes is written back
    /// unchanged.
    /// </summary>
    /// <param name="kat">The corpus case under test.</param>
    [TestMethod]
    [DynamicData(nameof(ValidCasesV10), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    [TestCategory("Regression")]
    public void Parse_WhenEveryLineOfACorpusDocumentHoldsAComment_ForV10_ShouldLoseNone(CorpusKat kat) =>
        AssertCommentsSurvive(kat);

    /// <summary>
    /// Verifies that every valid v1.1.0 corpus document, whose inline tables can hold line breaks and so comments, keeps
    /// every comment and value through a node tree, and that the document it writes is written back unchanged.
    /// </summary>
    /// <param name="kat">The corpus case under test.</param>
    [TestMethod]
    [DynamicData(nameof(ValidCasesV11), DynamicDataDisplayName = nameof(KatDisplayName.GetDisplayName), DynamicDataDisplayNameDeclaringType = typeof(KatDisplayName))]
    [TestCategory("Regression")]
    public void Parse_WhenEveryLineOfACorpusDocumentHoldsAComment_ForV11_ShouldLoseNone(CorpusKat kat) =>
        AssertCommentsSurvive(kat);

    /// <summary>
    /// Asserts that a corpus document keeps every comment and value through a node tree with comments put at the ends of
    /// its lines, on lines of their own, or both.
    /// </summary>
    /// <param name="kat">The corpus case under test.</param>
    private static void AssertCommentsSurvive(CorpusKat kat)
    {
        byte[] toml = File.ReadAllBytes(Path.Combine(CorpusRoot, kat.RelativePath));
        var plain = new TomlNodeOptions { SpecVersion = kat.SpecVersion };
        var options = new TomlNodeOptions { SpecVersion = kat.SpecVersion, PreserveComments = true };
        (string Inline, string Own)[] layouts =
        [
            (string.Empty, string.Empty), (" # {0}", string.Empty), (string.Empty, "# {0}\n"), (string.Empty, "\n# {0}\n"),
            (string.Empty, "# {0}\n\n"), ("# {0}", "# {0}\n\n\t# {0}\n"), (string.Empty, "\n# {0}\n\n"),
        ];

        foreach ((string inline, string own) in layouts)
        {
            byte[] commented = CommentEveryLine(toml, kat.SpecVersion, inline, own);
            byte[] written = TomlNode.Parse(commented, options)!.ToUtf8Bytes();
            string context = $"{kat.RelativePath}, '{inline}' and '{own}': wrote {Encoding.UTF8.GetString(written)} for {Encoding.UTF8.GetString(commented)}";

            CollectionAssert.AreEquivalent(Utf8TomlWriterTests.ReadComments(commented, kat.SpecVersion), Utf8TomlWriterTests.ReadComments(written), context);
            Assert.IsTrue(TomlNode.DeepEquals(TomlNode.Parse(toml, plain), TomlNode.Parse(written)), context);
            Assert.AreEqual(Encoding.UTF8.GetString(written), TomlNode.Parse(written, options)!.ToString(), context);
        }
    }

    /// <summary>
    /// Puts comments at the end of every line of a document, below every line, or both, wherever TOML allows them.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="version">The TOML version of the document.</param>
    /// <param name="inline">The text to put at the end of a line, with a place for the number of the comment.</param>
    /// <param name="own">The lines to put below a line, with places for the number of the comment.</param>
    /// <returns>The document with the comments.</returns>
    private static byte[] CommentEveryLine(byte[] toml, TomlSpecVersion version, string inline, string own)
    {
        // A line break inside a multi-line string is part of the string, and one after a comment ends the comment.
        var strings = new List<(int Start, int End)>();
        var commentEnds = new HashSet<int>();
        var reader = new Utf8TomlReader(toml, new TomlReaderOptions { SpecVersion = version });
        while (reader.Read())
        {
            if (reader.TokenType == TomlTokenType.String)
                strings.Add((reader.TokenStartIndex, reader.ValueStart + reader.ValueLength));
            else if (reader.TokenType == TomlTokenType.Comment)
                commentEnds.Add(reader.ValueStart + reader.ValueLength);
        }

        using var output = new MemoryStream();
        int number = 0;
        int copied = 0;
        for (int i = 0; i <= toml.Length; i++)
        {
            if ((i < toml.Length && toml[i] != (byte)'\n') || strings.Exists(text => i >= text.Start && i < text.End))
                continue;

            int lineEnd = i > 0 && i < toml.Length && toml[i - 1] == (byte)'\r' ? i - 1 : i;
            output.Write(toml, copied, lineEnd - copied);
            if (!commentEnds.Contains(lineEnd))
                output.Write(Encoding.UTF8.GetBytes(string.Format(CultureInfo.InvariantCulture, inline, ++number)));

            output.Write(i < toml.Length ? toml.AsSpan(lineEnd, i + 1 - lineEnd) : "\n"u8);
            output.Write(Encoding.UTF8.GetBytes(string.Format(CultureInfo.InvariantCulture, own, ++number)));
            copied = i + 1;
        }

        return output.ToArray();
    }
}
