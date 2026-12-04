// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.PlainFloats.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the reading of the decimal floats the reader reads in one pass - an optional sign, an integer part, and a
/// fraction or an exponent, without separators or a leading zero, whose significand and power of ten binary64 holds
/// exactly - on either side of every condition of that path: the number of digits, the size of the significand, the
/// power of ten, the number of exponent digits, the sign, the byte that ends the token, and the end of a block.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that a float either side of each limit of the one-pass read reads as the value
    /// <see cref="double.Parse(string, NumberStyles, IFormatProvider)" /> gives its literal, bit for bit, with the token
    /// span it spells.
    /// </summary>
    /// <param name="literal">The float literal.</param>
    [TestMethod]
    [DataRow("87.125", DisplayName = "fraction")]
    [DataRow("0.3125", DisplayName = "zero integer part")]
    [DataRow("12.5", DisplayName = "short fraction")]
    [DataRow("-1.5", DisplayName = "negative")]
    [DataRow("+1.5", DisplayName = "plus")]
    [DataRow("0.0", DisplayName = "zero")]
    [DataRow("-0.0", DisplayName = "negative zero")]
    [DataRow("+0.0", DisplayName = "positive zero")]
    [DataRow("0e0", DisplayName = "zero exponent")]
    [DataRow("-0e5", DisplayName = "negative zero, exponent")]
    [DataRow("1e5", DisplayName = "exponent")]
    [DataRow("1E5", DisplayName = "capital exponent")]
    [DataRow("1e+5", DisplayName = "exponent, plus")]
    [DataRow("1e-5", DisplayName = "exponent, minus")]
    [DataRow("1.5e3", DisplayName = "fraction and exponent")]
    [DataRow("1.5E-3", DisplayName = "fraction and capital exponent, minus")]
    [DataRow("0.1", DisplayName = "inexact tenth")]
    [DataRow("123456789012.345", DisplayName = "15 digits")]
    [DataRow("3.141592653589793", DisplayName = "16 digits")]
    [DataRow("1.2345678901234567", DisplayName = "17 digits, above 2^53")]
    [DataRow("123456789.0123456789", DisplayName = "19 digits")]
    [DataRow("1234567890.0123456789", DisplayName = "20 digits")]
    [DataRow("12345678901234567890.5", DisplayName = "20 integer digits")]
    [DataRow("9007199254740992e0", DisplayName = "significand 2^53")]
    [DataRow("9007199254740993e0", DisplayName = "significand 2^53 + 1")]
    [DataRow("0.9007199254740992", DisplayName = "significand 2^53, power -16")]
    [DataRow("0.9007199254740993", DisplayName = "significand 2^53 + 1, power -16")]
    [DataRow("9007199254740993e1", DisplayName = "significand 2^53 + 1, power 1")]
    [DataRow("9007199254740993e-22", DisplayName = "significand 2^53 + 1, power -22")]
    [DataRow("9007199254740991.0", DisplayName = "significand above 2^53 by its fraction digit")]
    [DataRow("0.30000000000000004", DisplayName = "17 fraction digits")]
    [DataRow("1e22", DisplayName = "power 22")]
    [DataRow("1e23", DisplayName = "power 23")]
    [DataRow("1e-22", DisplayName = "power -22")]
    [DataRow("1e-23", DisplayName = "power -23")]
    [DataRow("4.5e23", DisplayName = "power 22 after the fraction")]
    [DataRow("4.5e24", DisplayName = "power 23 after the fraction")]
    [DataRow("1.5e-21", DisplayName = "power -22 after the fraction")]
    [DataRow("1.5e-22", DisplayName = "power -23 after the fraction")]
    [DataRow("0.000000000000000001", DisplayName = "19 digits, leading zeros")]
    [DataRow("0.0000000000000000001", DisplayName = "20 digits, leading zeros")]
    [DataRow("0.0000000000000000000001", DisplayName = "23 digits, leading zeros")]
    [DataRow("1e001", DisplayName = "three exponent digits")]
    [DataRow("1e0001", DisplayName = "four exponent digits")]
    [DataRow("1e-022", DisplayName = "three exponent digits, minus")]
    [DataRow("1e308", DisplayName = "large power")]
    [DataRow("1e400", DisplayName = "beyond the range")]
    [DataRow("1e-400", DisplayName = "below the range")]
    [DataRow("5e-324", DisplayName = "smallest subnormal")]
    [DataRow("1.7976931348623157e308", DisplayName = "largest")]
    [DataRow("1_0.5", DisplayName = "separator in the integer part")]
    [DataRow("1.0_5", DisplayName = "separator in the fraction")]
    [DataRow("1e1_0", DisplayName = "separator in the exponent")]
    public void Read_WhenFloatIsEitherSideOfTheOnePassRead_ShouldReadTheValueDoubleParseGives(string literal)
    {
        double expected = double.Parse(literal.Replace("_", string.Empty, StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture);

        Utf8TomlReader reader = Create("a = " + literal + "\n");
        _ = reader.Read();

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(TomlTokenType.Float, reader.TokenType);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(reader.GetDouble()));
        Assert.AreEqual(literal, Encoding.UTF8.GetString(reader.ValueSpan));
        Assert.AreEqual(4, reader.TokenStartIndex);
        Assert.AreEqual(4 + literal.Length, reader.BytesConsumed);
    }

    /// <summary>
    /// Verifies that a float the one-pass read declines is rejected where, and with the message, the general read
    /// rejects it: a fraction or an exponent without digits, a second point, a byte that does not end a value, a
    /// leading zero, and a separator beside the point.
    /// </summary>
    /// <param name="literal">The literal.</param>
    /// <param name="column">The expected 1-based column of the error.</param>
    [TestMethod]
    [DataRow("1.", 7, DisplayName = "point alone")]
    [DataRow("1.e5", 9, DisplayName = "point before the exponent")]
    [DataRow("1e", 7, DisplayName = "exponent mark alone")]
    [DataRow("1e+", 8, DisplayName = "exponent sign alone")]
    [DataRow("1e-", 8, DisplayName = "exponent minus alone")]
    [DataRow("1.5e", 9, DisplayName = "exponent mark after the fraction")]
    [DataRow("1.5E+", 10, DisplayName = "exponent sign after the fraction")]
    [DataRow("1.5.3", 10, DisplayName = "second point")]
    [DataRow("1e5.3", 10, DisplayName = "point after the exponent")]
    [DataRow("1.5x", 9, DisplayName = "letter after the fraction")]
    [DataRow("01.5", 9, DisplayName = "leading zero")]
    [DataRow("00.5", 9, DisplayName = "two zeros")]
    [DataRow("-01.5", 10, DisplayName = "leading zero, negative")]
    [DataRow(".5", 7, DisplayName = "no integer part")]
    [DataRow("-.5", 8, DisplayName = "no integer part, negative")]
    [DataRow("1._5", 7, DisplayName = "separator after the point")]
    [DataRow("1_.5", 6, DisplayName = "separator before the point")]
    public void Read_WhenFloatIsDeclinedByTheOnePassRead_ShouldThrowWhereTheGeneralReadThrows(string literal, int column)
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader reader = Create("a = " + literal + "\n");
            while (reader.Read())
            {
            }
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlInvalidNumber, ex.Message);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
        Assert.AreEqual(column - 1, ex.Offset);
    }

    /// <summary>
    /// Verifies that a float ends at each byte that ends a value, and at the end of the final block, leaving that byte
    /// to the next token.
    /// </summary>
    /// <param name="toml">The document, whose float is <c>4.25</c>.</param>
    /// <param name="next">The token after the float.</param>
    [TestMethod]
    [DataRow("a = 4.25 \n", TomlTokenType.None, DisplayName = "space")]
    [DataRow("a = 4.25\t\n", TomlTokenType.None, DisplayName = "tab")]
    [DataRow("a = 4.25\n", TomlTokenType.None, DisplayName = "newline")]
    [DataRow("a = 4.25\r\n", TomlTokenType.None, DisplayName = "CRLF")]
    [DataRow("a = 4.25#c\n", TomlTokenType.Comment, DisplayName = "comment")]
    [DataRow("a = 4.25", TomlTokenType.None, DisplayName = "end of the final block")]
    [DataRow("a = [4.25,1]\n", TomlTokenType.Integer, DisplayName = "comma")]
    [DataRow("a = [4.25]\n", TomlTokenType.EndArray, DisplayName = "bracket")]
    [DataRow("a = {b = 4.25}\n", TomlTokenType.EndInlineTable, DisplayName = "brace")]
    public void Read_WhenFloatEndsAtAValueTerminator_ShouldReadItAndLeaveTheTerminator(string toml, TomlTokenType next)
    {
        Utf8TomlReader reader = Create(toml);
        while (reader.Read() && reader.TokenType != TomlTokenType.Float)
        {
        }

        Assert.AreEqual(4.25, reader.GetDouble());
        Assert.AreEqual("4.25", Encoding.UTF8.GetString(reader.ValueSpan));
        _ = reader.Read();
        Assert.AreEqual(next, reader.TokenType);
    }

    /// <summary>
    /// Verifies that a float that reaches the end of a block that is not final is left for the next block, which may
    /// continue its fraction or exponent, and that the reader resumed with the rest reads the whole float.
    /// </summary>
    /// <param name="head">The part of the float in the first block.</param>
    /// <param name="tail">The rest of the float, in the next block.</param>
    /// <param name="expected">The value of the whole float.</param>
    [TestMethod]
    [DataRow("1.2", "5\n", 1.25, DisplayName = "fraction")]
    [DataRow("1.", "5\n", 1.5, DisplayName = "after the point")]
    [DataRow("1.5e", "2\n", 150.0, DisplayName = "after the exponent mark")]
    [DataRow("1.5e2", "0\n", 1.5e20, DisplayName = "exponent")]
    public void Read_WhenFloatReachesTheEndOfANonFinalBlock_ShouldWaitForTheNextBlock(string head, string tail, double expected)
    {
        byte[] first = Encoding.UTF8.GetBytes("a = " + head);
        var reader = new Utf8TomlReader(first, isFinalBlock: false, new TomlReaderState());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(TomlTokenType.Key, reader.TokenType);

        Assert.IsFalse(reader.Read());
        Assert.AreEqual(3, reader.BytesConsumed);

        byte[] rest = [.. first[3..], .. Encoding.UTF8.GetBytes(tail)];
        var next = new Utf8TomlReader(rest, isFinalBlock: true, reader.CurrentState);
        Assert.IsTrue(next.Read());
        Assert.AreEqual(TomlTokenType.Float, next.TokenType);
        Assert.AreEqual(expected, next.GetDouble());
    }

    /// <summary>
    /// Verifies that seeded floats, spelled every way the one-pass read takes or declines - shortest round trip,
    /// scientific, fixed, and random digit strings with random exponents - read as the value
    /// <see cref="double.Parse(string, NumberStyles, IFormatProvider)" /> gives each literal, bit for bit.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenFloatIsSeeded_ShouldReadTheValueDoubleParseGives()
    {
        var random = new Random(20261130);
        var literals = new List<string>();
        for (int i = 0; i < 20_000; i++)
        {
            double value = BitConverter.Int64BitsToDouble(random.NextInt64(long.MinValue, long.MaxValue));
            if (double.IsFinite(value))
            {
                literals.Add(value.ToString("E16", CultureInfo.InvariantCulture));
                literals.Add(value.ToString("R", CultureInfo.InvariantCulture));
            }

            double small = (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-25, 26));
            literals.Add(small.ToString("R", CultureInfo.InvariantCulture));
            literals.Add(small.ToString("E" + random.Next(0, 20).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
            literals.Add(small.ToString("F" + random.Next(1, 25).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

            int integerDigits = random.Next(1, 12);
            int fractionDigits = random.Next(0, 14);
            var text = new StringBuilder();
            if (random.Next(3) == 0)
                text.Append(random.Next(2) == 0 ? '-' : '+');

            text.Append(integerDigits == 1 ? (char)('0' + random.Next(10)) : (char)('1' + random.Next(9)));
            for (int d = 1; d < integerDigits; d++)
                text.Append((char)('0' + random.Next(10)));

            if (fractionDigits > 0 || random.Next(2) == 0)
            {
                text.Append('.').Append((char)('0' + random.Next(10)));
                for (int d = 1; d < fractionDigits; d++)
                    text.Append((char)('0' + random.Next(10)));
            }

            if (random.Next(2) == 0)
                text.Append(random.Next(2) == 0 ? 'e' : 'E').Append(random.Next(2) == 0 ? "-" : string.Empty).Append(random.Next(0, 30).ToString(CultureInfo.InvariantCulture));

            literals.Add(text.ToString());
        }

        foreach (string raw in literals)
        {
            // A literal without a point or an exponent reads as an integer, so it is given a fraction.
            string literal = raw.Contains('.', StringComparison.Ordinal) || raw.Contains('E', StringComparison.OrdinalIgnoreCase) ? raw : raw + ".0";
            double expected = double.Parse(literal, NumberStyles.Float, CultureInfo.InvariantCulture);

            Utf8TomlReader reader = Create("a = " + literal + "\n");
            _ = reader.Read();
            _ = reader.Read();

            Assert.AreEqual(TomlTokenType.Float, reader.TokenType, literal);
            Assert.AreEqual(BitConverter.DoubleToInt64Bits(expected), BitConverter.DoubleToInt64Bits(reader.GetDouble()), literal);
        }
    }
}
