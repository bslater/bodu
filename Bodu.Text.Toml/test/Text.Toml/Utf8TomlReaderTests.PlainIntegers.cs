// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.PlainIntegers.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the reading of the decimal integers the reader reads in one pass - an optional sign and at most eighteen
/// digits, without separators or a leading zero - on either side of every condition of that path: the number of
/// digits, the sign, a leading zero, the byte that ends the token, and the end of a block.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that an integer either side of eighteen digits, the most the one-pass read takes, reads as its value,
    /// with the token span it spells.
    /// </summary>
    /// <param name="literal">The integer literal.</param>
    /// <param name="expected">The value it spells.</param>
    [TestMethod]
    [DataRow("12345678901234567", 12_345_678_901_234_567L, DisplayName = "17 digits")]
    [DataRow("123456789012345678", 123_456_789_012_345_678L, DisplayName = "18 digits")]
    [DataRow("1234567890123456789", 1_234_567_890_123_456_789L, DisplayName = "19 digits")]
    [DataRow("9223372036854775807", long.MaxValue, DisplayName = "largest")]
    [DataRow("-9223372036854775808", long.MinValue, DisplayName = "smallest")]
    [DataRow("-123456789012345678", -123_456_789_012_345_678L, DisplayName = "18 digits, negative")]
    [DataRow("+123456789012345678", 123_456_789_012_345_678L, DisplayName = "18 digits, plus")]
    [DataRow("0", 0L, DisplayName = "zero")]
    [DataRow("-0", 0L, DisplayName = "negative zero")]
    [DataRow("+0", 0L, DisplayName = "positive zero")]
    [DataRow("7", 7L, DisplayName = "one digit")]
    [DataRow("1_000", 1_000L, DisplayName = "separator")]
    public void Read_WhenIntegerIsEitherSideOfTheOnePassRead_ShouldReadItsValue(string literal, long expected)
    {
        Utf8TomlReader reader = Create("a = " + literal + "\n");
        _ = reader.Read();

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(TomlTokenType.Integer, reader.TokenType);
        Assert.AreEqual(expected, reader.GetInt64());
        Assert.AreEqual(literal, Encoding.UTF8.GetString(reader.ValueSpan));
        Assert.AreEqual(4, reader.TokenStartIndex);
        Assert.AreEqual(4 + literal.Length, reader.BytesConsumed);
    }

    /// <summary>
    /// Verifies that an integer the one-pass read declines is rejected where, and with the message, the general read
    /// rejects it: too many digits for the range, a leading zero, a sign alone, and a digit run that ends in a byte
    /// that does not end a value.
    /// </summary>
    /// <param name="literal">The literal.</param>
    /// <param name="column">The expected 1-based column of the error.</param>
    /// <param name="outOfRange">Whether the error is the range error rather than the malformed-number error.</param>
    [TestMethod]
    [DataRow("92233720368547758070", 25, true, DisplayName = "20 digits")]
    [DataRow("9223372036854775808", 24, true, DisplayName = "above the largest")]
    [DataRow("00", 7, false, DisplayName = "two zeros")]
    [DataRow("012", 8, false, DisplayName = "leading zero")]
    [DataRow("-012", 9, false, DisplayName = "leading zero, negative")]
    [DataRow("-", 6, false, DisplayName = "minus alone")]
    [DataRow("+", 6, false, DisplayName = "plus alone")]
    [DataRow("12a", 8, false, DisplayName = "letter after the digits")]
    [DataRow("12=", 8, false, DisplayName = "equals after the digits")]
    public void Read_WhenIntegerIsDeclinedByTheOnePassRead_ShouldThrowWhereTheGeneralReadThrows(string literal, int column, bool outOfRange)
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader reader = Create("a = " + literal + "\n");
            while (reader.Read())
            {
            }
        });

        Assert.AreEqual(outOfRange ? TomlResourceStrings.Format_Invalid_TomlIntegerOutOfRange : TomlResourceStrings.Format_Invalid_TomlInvalidNumber, ex.Message);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that an integer ends at each byte that ends a value, and at the end of the final block, leaving that
    /// byte to the next token.
    /// </summary>
    /// <param name="toml">The document, whose integer is <c>42</c>.</param>
    /// <param name="next">The token after the integer.</param>
    [TestMethod]
    [DataRow("a = 42 \n", TomlTokenType.None, DisplayName = "space")]
    [DataRow("a = 42\t\n", TomlTokenType.None, DisplayName = "tab")]
    [DataRow("a = 42\n", TomlTokenType.None, DisplayName = "newline")]
    [DataRow("a = 42\r\n", TomlTokenType.None, DisplayName = "CRLF")]
    [DataRow("a = 42#c\n", TomlTokenType.Comment, DisplayName = "comment")]
    [DataRow("a = 42", TomlTokenType.None, DisplayName = "end of the final block")]
    [DataRow("a = [42,1]\n", TomlTokenType.Integer, DisplayName = "comma")]
    [DataRow("a = [42]\n", TomlTokenType.EndArray, DisplayName = "bracket")]
    [DataRow("a = {b = 42}\n", TomlTokenType.EndInlineTable, DisplayName = "brace")]
    public void Read_WhenIntegerEndsAtAValueTerminator_ShouldReadItAndLeaveTheTerminator(string toml, TomlTokenType next)
    {
        Utf8TomlReader reader = Create(toml);
        while (reader.Read() && reader.TokenType != TomlTokenType.Integer)
        {
        }

        Assert.AreEqual(42L, reader.GetInt64());
        Assert.AreEqual("42", Encoding.UTF8.GetString(reader.ValueSpan));
        _ = reader.Read();
        Assert.AreEqual(next, reader.TokenType);
    }

    /// <summary>
    /// Verifies that an integer that reaches the end of a block that is not final is left for the next block, which
    /// may continue its digits, and that the reader resumed with the rest reads the whole integer.
    /// </summary>
    [TestMethod]
    public void Read_WhenIntegerReachesTheEndOfANonFinalBlock_ShouldWaitForTheNextBlock()
    {
        byte[] first = Encoding.UTF8.GetBytes("a = 12");
        var reader = new Utf8TomlReader(first, isFinalBlock: false, new TomlReaderState());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(TomlTokenType.Key, reader.TokenType);

        Assert.IsFalse(reader.Read());
        Assert.AreEqual(3, reader.BytesConsumed);

        byte[] rest = [.. first[3..], .. "345\n"u8.ToArray()];
        var next = new Utf8TomlReader(rest, isFinalBlock: true, reader.CurrentState);
        Assert.IsTrue(next.Read());
        Assert.AreEqual(12_345L, next.GetInt64());
    }
}
