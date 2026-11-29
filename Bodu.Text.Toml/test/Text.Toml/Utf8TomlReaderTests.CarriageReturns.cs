// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.CarriageReturns.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the reading of a carriage return in each scan state where a newline may stand: as the first byte of a
/// CRLF newline, including one whose line feed is still to come in the next block, and alone, where it is an error
/// raised at the carriage return.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// A TOML v1.0.0 document whose every line ends in CRLF, with a CRLF newline in each scan state that reads one:
    /// blank lines between expressions, the line ends after a comment, a key/value pair and a header, and the newlines
    /// and comments between the elements of an array.
    /// </summary>
    private const string CrlfDocument =
        "\r\n" +
        "# comment\r\n" +
        "\r\n" +
        "a = 1\r\n" +
        "  \r\n" +
        "[t]\r\n" +
        "\r\n" +
        "b = [\r\n" +
        "  1,\r\n" +
        "  2 # two\r\n" +
        "  ,\r\n" +
        "]\r\n" +
        "c = 'x' # trailing\r\n" +
        "[[u]]\r\n" +
        "d = \"\"\"\r\nline\r\n\"\"\"\r\n";

    /// <summary>
    /// A TOML v1.1.0 document whose inline table spans lines that end in CRLF, with a comment among its members.
    /// </summary>
    private const string CrlfInlineTableDocument =
        "e = {\r\n" +
        "  x = 1,\r\n" +
        "  # member comment\r\n" +
        "  y = 2\r\n" +
        "}\r\n";

    /// <summary>
    /// Verifies that a document of CRLF newlines read a few bytes at a time gives the tokens a single read gives, so
    /// that a block ending between the carriage return and the line feed of any newline is resumed exactly.
    /// </summary>
    /// <param name="chunkSize">The number of new bytes supplied per block.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Read_WhenCrlfDocumentIsChunked_ShouldMatchSinglePassTokenStream(int chunkSize)
    {
        Utf8TomlReader single = Create(CrlfDocument);
        List<string> expected = Drain(ref single);

        CollectionAssert.AreEqual(expected, DrainChunked(CrlfDocument, chunkSize), $"chunk size {chunkSize}");
    }

    /// <summary>
    /// Verifies that a TOML v1.1.0 inline table of CRLF newlines read a few bytes at a time gives the tokens a single
    /// read gives.
    /// </summary>
    /// <param name="chunkSize">The number of new bytes supplied per block.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Read_WhenCrlfInlineTableIsChunked_ShouldMatchSinglePassTokenStream(int chunkSize)
    {
        Utf8TomlReader single = Create(CrlfInlineTableDocument, TomlSpecVersion.V1_1);
        List<string> expected = Drain(ref single);

        CollectionAssert.AreEqual(expected, DrainChunked(CrlfInlineTableDocument, chunkSize, TomlSpecVersion.V1_1), $"chunk size {chunkSize}");
    }

    /// <summary>
    /// Verifies that a carriage return not followed by a line feed is rejected at the carriage return, with the error
    /// of the state that reads it: a line that should end, a blank line that becomes a key, a comment, an array, a
    /// value, and a TOML v1.1.0 inline table.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="error">The name of the expected message.</param>
    /// <param name="column">The expected 1-based column of the error, which is the carriage return's.</param>
    /// <param name="v11">Whether the document is read as TOML v1.1.0.</param>
    [TestMethod]
    [DataRow("a = 1\rb = 2\n", "ExpectedNewline", 6, false, DisplayName = "after a value")]
    [DataRow("a = 1 \r", "ExpectedNewline", 7, false, DisplayName = "at the end of the document")]
    [DataRow("[t]\rb = 1\n", "ExpectedNewline", 4, false, DisplayName = "after a header")]
    [DataRow("\rb = 1\n", "ExpectedKey", 1, false, DisplayName = "on a blank line")]
    [DataRow("# c\rb\n", "ControlCharacter", 4, false, DisplayName = "in a comment")]
    [DataRow("a = [1\r, 2]\n", "InvalidArray", 7, false, DisplayName = "after an array element")]
    [DataRow("a = [\r1]\n", "ExpectedValue", 6, false, DisplayName = "before an array element")]
    [DataRow("a = \r1\n", "ExpectedValue", 5, false, DisplayName = "before a value")]
    [DataRow("a = {x = 1\r}\n", "InvalidInlineTable", 11, true, DisplayName = "in an inline table")]
    public void Read_WhenCarriageReturnIsNotFollowedByLineFeed_ShouldThrowAtTheCarriageReturn(string toml, string error, int column, bool v11)
    {
        string expected = error switch
        {
            "ExpectedNewline" => TomlResourceStrings.Format_Invalid_TomlExpectedNewline,
            "ExpectedKey" => TomlResourceStrings.Format_Invalid_TomlExpectedKey,
            "ControlCharacter" => TomlResourceStrings.Format_Invalid_TomlControlCharacter,
            "InvalidArray" => TomlResourceStrings.Format_Invalid_TomlInvalidArray,
            "ExpectedValue" => TomlResourceStrings.Format_Invalid_TomlExpectedValue,
            _ => TomlResourceStrings.Format_Invalid_TomlInvalidInlineTable,
        };

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader reader = Create(toml, v11 ? TomlSpecVersion.V1_1 : TomlSpecVersion.V1_0);
            while (reader.Read())
            {
            }
        });

        Assert.AreEqual(expected, ex.Message);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
    }
}
