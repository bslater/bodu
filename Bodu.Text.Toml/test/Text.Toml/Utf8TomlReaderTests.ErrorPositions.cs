// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.ErrorPositions.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the message and the position of the error each scan state raises at the byte it cannot read: in a header
/// path, a key path, a value, an array, an inline table, a string, and at the end of a line, on the first line and
/// after a newline of either form.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that a malformed document is rejected with the error of the state that reads the offending byte, at
    /// that byte's line and column, or at the end of the document when the document ends too soon.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="error">The name of the expected message.</param>
    /// <param name="line">The expected 1-based line of the error.</param>
    /// <param name="column">The expected 1-based column of the error.</param>
    [TestMethod]
    [DataRow("[[a]\nb = 1\n", "UnterminatedTable", 1, 5, DisplayName = "array-table header closed by one bracket")]
    [DataRow("[[a]", "UnterminatedTable", 1, 5, DisplayName = "array-table header ending after one bracket")]
    [DataRow("[[a] ]\n", "UnterminatedTable", 1, 5, DisplayName = "array-table header brackets apart")]
    [DataRow("[a", "UnterminatedTable", 1, 3, DisplayName = "table header ending after its key")]
    [DataRow("[a b]\n", "UnterminatedTable", 1, 4, DisplayName = "table header with two keys")]
    [DataRow("[a.]\n", "ExpectedKey", 1, 4, DisplayName = "table header ending in a dot")]
    [DataRow("a", "ExpectedEquals", 1, 2, DisplayName = "key ending the document")]
    [DataRow("a b = 1\n", "ExpectedEquals", 1, 3, DisplayName = "two keys")]
    [DataRow("a =", "ExpectedValue", 1, 4, DisplayName = "equals ending the document")]
    [DataRow("a = [1,", "InvalidArray", 1, 8, DisplayName = "array ending after a comma")]
    [DataRow("a = [1 2]\n", "InvalidArray", 1, 8, DisplayName = "array elements without a comma")]
    [DataRow("a = 1 2\n", "ExpectedNewline", 1, 7, DisplayName = "two values")]
    [DataRow("[t] x\n", "ExpectedNewline", 1, 5, DisplayName = "text after a header")]
    [DataRow("a = {x = 1 y = 2}\n", "InvalidInlineTable", 1, 12, DisplayName = "inline table members without a comma")]
    [DataRow("a = \"x", "UnterminatedString", 1, 7, DisplayName = "string ending the document")]
    [DataRow("a = \"x\ny\"\n", "UnterminatedString", 1, 7, DisplayName = "string across a newline")]
    [DataRow("a = 1\nb c\n", "ExpectedEquals", 2, 3, DisplayName = "two keys on the second line")]
    [DataRow("a = 1\r\nb c\r\n", "ExpectedEquals", 2, 3, DisplayName = "two keys after a CRLF")]
    [DataRow("a = [\n1\n2]\n", "InvalidArray", 3, 1, DisplayName = "array elements on lines without a comma")]
    public void Read_WhenDocumentIsMalformed_ShouldThrowTheStatesErrorAtTheOffendingByte(string toml, string error, int line, int column)
    {
        string expected = error switch
        {
            "UnterminatedTable" => TomlResourceStrings.Format_Invalid_TomlUnterminatedTable,
            "ExpectedKey" => TomlResourceStrings.Format_Invalid_TomlExpectedKey,
            "ExpectedEquals" => TomlResourceStrings.Format_Invalid_TomlExpectedEquals,
            "ExpectedValue" => TomlResourceStrings.Format_Invalid_TomlExpectedValue,
            "InvalidArray" => TomlResourceStrings.Format_Invalid_TomlInvalidArray,
            "ExpectedNewline" => TomlResourceStrings.Format_Invalid_TomlExpectedNewline,
            "InvalidInlineTable" => TomlResourceStrings.Format_Invalid_TomlInvalidInlineTable,
            _ => TomlResourceStrings.Format_Invalid_TomlUnterminatedString,
        };

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader reader = Create(toml);
            while (reader.Read())
            {
            }
        });

        Assert.AreEqual(expected, ex.Message);
        Assert.AreEqual(line, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
    }
}
