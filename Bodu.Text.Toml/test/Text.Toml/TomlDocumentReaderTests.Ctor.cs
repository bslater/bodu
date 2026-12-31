// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentReaderTests.Ctor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;
using Bodu.Text.Toml.Writer;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the <see cref="TomlDocumentReader" /> constructor, which reads the whole document: where the
/// <see cref="TomlFormatException" /> it throws for a malformed document says the error is (its line, its column and
/// its byte offset), and that the values it reads do not depend on the current culture.
/// </summary>
public sealed partial class TomlDocumentReaderTests
{
    /// <summary>
    /// Verifies that a key defined a second time is reported at the definition that repeats it: a repeated key and a
    /// repeated dotted key at the first column of the repeating line, and a repeated table header on its own line.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenKeyIsRedefined_ShouldReportTheRedefinition()
    {
        TomlFormatException repeatedKey = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("a = 1\nb = 2\nb = 3\n");
        });
        TomlFormatException repeatedDottedKey = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("foo.bar = 1\nfoo.bar = 2\n");
        });
        TomlFormatException repeatedHeader = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("[a]\nx = 1\n[a]\ny = 2\n");
        });

        Assert.AreEqual(3, repeatedKey.LineNumber, "The line of the repeated key.");
        Assert.AreEqual(1, repeatedKey.ColumnNumber, "The column of the repeated key.");
        Assert.AreEqual(2, repeatedDottedKey.LineNumber, "The line of the repeated dotted key.");
        Assert.AreEqual(1, repeatedDottedKey.ColumnNumber, "The column of the repeated dotted key.");
        Assert.AreEqual(3, repeatedHeader.LineNumber, "The line of the repeated table header.");
    }

    /// <summary>
    /// Verifies that an error about a key, found only once its value has been read, is reported where the key starts: a
    /// redefined key, whether bare, dotted, quoted or given a multi-line value, a dotted key over a value, a dotted key
    /// that extends an inline table or a table a header defined, and the same inside an inline table.
    /// </summary>
    /// <param name="toml">The document, whose last key cannot be assigned.</param>
    /// <param name="line">The expected 1-based line of the key.</param>
    /// <param name="column">The expected 1-based column of the key.</param>
    /// <param name="offset">The expected zero-based byte offset of the key.</param>
    [TestMethod]
    [DataRow("a = 1\nb = 2\nb = 3\n", 3, 1, 12, DisplayName = "redefined bare key")]
    [DataRow("foo.bar = 1\nfoo.bar = 2\n", 2, 1, 12, DisplayName = "redefined dotted key")]
    [DataRow("a = 1\n  \"a\" = 2\n", 2, 3, 8, DisplayName = "redefined quoted key")]
    [DataRow("a = 1\na = [\n  2,\n]\n", 2, 1, 6, DisplayName = "redefined key with a multi-line value")]
    [DataRow("a = 1\na.b = 2\n", 2, 1, 6, DisplayName = "dotted key over a value")]
    [DataRow("a = { b = 1 }\na.c = 2\n", 2, 1, 14, DisplayName = "dotted key extending an inline table")]
    [DataRow("[a.b]\nx = 1\n[a]\nb.y = 2\n", 4, 1, 16, DisplayName = "dotted key extending a header's table")]
    [DataRow("t = { a = 1, a = 2 }\n", 1, 14, 13, DisplayName = "redefined key in an inline table")]
    [DataRow("t = { a.b = 1, a.b = 2 }\n", 1, 16, 15, DisplayName = "redefined dotted key in an inline table")]
    [DataRow("t = { a = 1, a.b = 2 }\n", 1, 14, 13, DisplayName = "dotted key over a value in an inline table")]
    [DataRow("t = { a = { b = 1 }, a.c = 2 }\n", 1, 22, 21, DisplayName = "dotted key extending an inline table in an inline table")]
    public void Ctor_WhenKeyCannotBeAssigned_ShouldReportWhereTheKeyStarts(string toml, int line, int column, int offset)
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create(toml);
        });

        Assert.AreEqual(line, ex.LineNumber, "The line of the key.");
        Assert.AreEqual(column, ex.ColumnNumber, "The column of the key.");
        Assert.AreEqual(offset, ex.Offset, "The offset of the key.");
    }

    /// <summary>
    /// Verifies that a key with no equals sign on a last line that has no line feed is reported on that line.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenLastLineHasNoNewline_ShouldReportThatLine()
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("a = 1\nb = 2\nc");
        });

        Assert.AreEqual(3, ex.LineNumber);
    }

    /// <summary>
    /// Verifies that a character outside the bare-key set is reported once, at the first byte of its UTF-8 encoding: a
    /// key spelled U+03BC, and a line that opens with U+3000.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenBareKeyHasMultiByteCharacter_ShouldReportItsFirstByte()
    {
        TomlFormatException greekKey = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("\u03BC = \"greek small letter mu\"\n");
        });
        TomlFormatException ideographicSpace = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("a = 1\n\u3000foo = \"bar\"\n");
        });

        Assert.AreEqual(1, greekKey.LineNumber, "The line of U+03BC.");
        Assert.AreEqual(1, greekKey.ColumnNumber, "The column of U+03BC.");
        Assert.AreEqual(0, greekKey.Offset, "The offset of U+03BC.");
        Assert.AreEqual(2, ideographicSpace.LineNumber, "The line of U+3000.");
        Assert.AreEqual(1, ideographicSpace.ColumnNumber, "The column of U+3000.");
        Assert.AreEqual(6, ideographicSpace.Offset, "The offset of U+3000.");
    }

    /// <summary>
    /// Verifies that a digit separator directly after a radix prefix is reported at the separator, not at the start of
    /// the value.
    /// </summary>
    /// <param name="toml">
    /// The document, whose value puts a separator after a binary, hexadecimal or octal prefix.
    /// </param>
    [TestMethod]
    [DataRow("us-after-bin = 0b_1", DisplayName = "binary")]
    [DataRow("us-after-hex = 0x_1", DisplayName = "hexadecimal")]
    [DataRow("us-after-oct = 0o_1", DisplayName = "octal")]
    public void Ctor_WhenDigitSeparatorFollowsRadixPrefix_ShouldReportSeparator(string toml)
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create(toml);
        });

        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(18, ex.ColumnNumber);
        Assert.AreEqual(17, ex.Offset);
    }

    /// <summary>
    /// Verifies that a malformed number is reported at the character that makes it one, or, where a digit is missing, at
    /// the place the digit should be.
    /// </summary>
    /// <param name="value">The value of the document's one key, which starts at column 5.</param>
    /// <param name="column">The column of the offending character.</param>
    [TestMethod]
    [DataRow("@", 5, DisplayName = "not a number at all")]
    [DataRow("nope", 5, DisplayName = "a word with an exponent letter")]
    [DataRow("12x4", 7, DisplayName = "a letter in an integer")]
    [DataRow("-1x", 7, DisplayName = "a letter in a signed integer")]
    [DataRow("1_0x", 8, DisplayName = "a letter after a separator")]
    [DataRow("+-1", 6, DisplayName = "a second sign")]
    [DataRow("+", 6, DisplayName = "a sign alone")]
    [DataRow("007", 5, DisplayName = "leading zeros")]
    [DataRow("-01", 6, DisplayName = "a leading zero after a sign")]
    [DataRow("0x1g", 8, DisplayName = "a letter past f in a hexadecimal integer")]
    [DataRow("0x1_2g", 10, DisplayName = "a letter past f after a separator")]
    [DataRow("0o18", 8, DisplayName = "an eight in an octal integer")]
    [DataRow("0b12", 8, DisplayName = "a two in a binary integer")]
    [DataRow("0x", 7, DisplayName = "a prefix alone")]
    [DataRow("+0x1", 7, DisplayName = "a prefix after a sign")]
    [DataRow(".5", 5, DisplayName = "a fraction without a whole part")]
    [DataRow("1.", 7, DisplayName = "a point without a fraction")]
    [DataRow("1.e5", 7, DisplayName = "an exponent directly after the point")]
    [DataRow("1.2.3", 8, DisplayName = "a second point")]
    [DataRow("01.5", 5, DisplayName = "a leading zero in a float")]
    [DataRow("-01.5", 6, DisplayName = "a leading zero in a signed float")]
    [DataRow("1e", 7, DisplayName = "an exponent without digits")]
    [DataRow("1e+", 8, DisplayName = "a signed exponent without digits")]
    [DataRow("1_0.2_0x", 12, DisplayName = "a letter in a float after separators")]
    [DataRow("1_0.2_0.3", 12, DisplayName = "a second point after separators")]
    public void Ctor_WhenNumberIsMalformed_ShouldReportTheOffendingCharacter(string value, int column) =>
        AssertValueErrorColumn(value, column);

    /// <summary>
    /// Verifies that an integer outside the range of a 64-bit integer is reported where it starts.
    /// </summary>
    /// <param name="value">The value of the document's one key, which starts at column 5.</param>
    [TestMethod]
    [DataRow("9223372036854775808", DisplayName = "one past the largest")]
    [DataRow("-9223372036854775809", DisplayName = "one below the smallest")]
    [DataRow("99999999999999999999999", DisplayName = "past an unsigned 64-bit integer")]
    [DataRow("-99999999999999999999999", DisplayName = "far below the smallest")]
    [DataRow("0x8000000000000000", DisplayName = "one past the largest, in hexadecimal")]
    [DataRow("0xfffffffffffffffff", DisplayName = "past an unsigned 64-bit integer, in hexadecimal")]
    public void Ctor_WhenIntegerIsOutOfRange_ShouldReportItsStart(string value) =>
        AssertValueErrorColumn(value, 5);

    /// <summary>
    /// Verifies that a date or time with a component out of range, or that is not a digit where one belongs, is reported
    /// at that component or character.
    /// </summary>
    /// <param name="value">The value of the document's one key, which starts at column 5.</param>
    /// <param name="column">The column of the component or character.</param>
    [TestMethod]
    [DataRow("0000-01-01", 5, DisplayName = "year zero")]
    [DataRow("2020-13-01", 10, DisplayName = "month thirteen")]
    [DataRow("2020-00-01", 10, DisplayName = "month zero")]
    [DataRow("2020-01-32", 13, DisplayName = "day thirty-two")]
    [DataRow("2020-01-00", 13, DisplayName = "day zero")]
    [DataRow("2021-02-29", 13, DisplayName = "a leap day in another year")]
    [DataRow("2020-1x-01", 11, DisplayName = "a letter in the month")]
    [DataRow("2020-1", 11, DisplayName = "half a month")]
    [DataRow("2020/01/01", 9, DisplayName = "slashes")]
    [DataRow("2020-13-01T00:00:00", 10, DisplayName = "month thirteen of a local date-time")]
    [DataRow("2020-02-30 00:00:00", 13, DisplayName = "day thirty of February in a local date-time")]
    [DataRow("2020-01-01T24:00:00", 16, DisplayName = "hour twenty-four")]
    [DataRow("2020-01-01T00:60:00", 19, DisplayName = "minute sixty")]
    [DataRow("2020-01-01T00:00:61", 22, DisplayName = "second sixty-one")]
    [DataRow("2020-01-01T00:00:60Z", 22, DisplayName = "a leap second")]
    [DataRow("2020-01-01T00:00:0xZ", 23, DisplayName = "a letter in the seconds")]
    [DataRow("2020-13-01T00:00:00Z", 10, DisplayName = "month thirteen of an offset date-time")]
    [DataRow("2020-01-01T00:00:00+24:00", 25, DisplayName = "offset hour twenty-four")]
    [DataRow("2020-01-01T00:00:00-01:60", 28, DisplayName = "offset minute sixty")]
    [DataRow("2020-01-01T00:00:00+15:00", 24, DisplayName = "an offset past fourteen hours")]
    [DataRow("0001-01-01T00:00:00+01:00", 5, DisplayName = "an instant before the calendar")]
    [DataRow("24:00:00", 5, DisplayName = "hour twenty-four of a local time")]
    [DataRow("00:60:00", 8, DisplayName = "minute sixty of a local time")]
    [DataRow("00:00:61", 11, DisplayName = "second sixty-one of a local time")]
    [DataRow("00:00:60", 11, DisplayName = "a leap second of a local time")]
    [DataRow("00:0x:00", 9, DisplayName = "a letter in the minutes of a local time")]
    public void Ctor_WhenDateOrTimeIsInvalid_ShouldReportTheComponent(string value, int column) =>
        AssertValueErrorColumn(value, column);

    /// <summary>
    /// Verifies that a duplicate key in a document with CRLF line endings is reported at the same line and column as in
    /// the same document with LF line endings.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenDocumentUsesCrlf_ShouldReportSameLineAndColumnAsLf()
    {
        TomlFormatException crlf = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("\r\n[t1]\r\n[t2]\r\na = 1\r\na = 2\r\n");
        });
        TomlFormatException lf = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("\n[t1]\n[t2]\na = 1\na = 2\n");
        });

        Assert.AreEqual(5, crlf.LineNumber, "The line reported with CRLF line endings.");
        Assert.AreEqual(5, lf.LineNumber, "The line reported with LF line endings.");
        Assert.AreEqual(lf.ColumnNumber, crlf.ColumnNumber, "The column reported with CRLF line endings.");
    }

    /// <summary>
    /// Verifies that a value missing at the end of a line is reported on that line, at its line feed, not at the start
    /// of the next line.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenErrorIsAtEndOfLine_ShouldReportThatLine()
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("key =\nnext = 1\n");
        });

        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(6, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that an escape whose backslash is followed by a three-byte character is reported at the first byte of
    /// that character, never inside it.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenEscapeIsFollowedByMultiByteCharacter_ShouldReportThatCharacter()
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("\"\\\u1F82r\"");
        });

        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(3, ex.ColumnNumber);
        Assert.AreEqual(2, ex.Offset);
    }

    /// <summary>
    /// Verifies that a key with no equals sign at the end of the input is reported within the input: on line 1, at an
    /// offset no greater than the input's length, and at the column one past that offset.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenErrorIsAtEndOfInput_ShouldReportPositionWithinInput()
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("asdf");
        });

        Assert.AreEqual(1, ex.LineNumber);
        Assert.IsNotNull(ex.Offset);
        Assert.IsLessThanOrEqualTo(4, ex.Offset.Value);
        Assert.AreEqual(ex.Offset + 1, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that a document consisting of one four-byte character is reported at that character's first byte.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenDocumentIsOneMultiByteCharacter_ShouldReportItsFirstByte()
    {
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("\U0001F600");
        });

        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(1, ex.ColumnNumber);
        Assert.AreEqual(0, ex.Offset);
    }

    /// <summary>
    /// Verifies that a float is read, and written back by <see cref="Utf8TomlWriter" />, with a period as its decimal
    /// separator when the current culture uses a comma.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenCurrentCultureUsesCommaDecimalSeparator_ShouldReadFloats()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        double read;
        var buffer = new ArrayBufferWriter<byte>();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.AreEqual(",", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, "The culture under test uses a comma.");

            TomlDocumentReader reader = Create("a = 1.5\n");
            ExpectStartTable(ref reader);
            ExpectProperty(ref reader, "a");
            ExpectToken(ref reader, TomlTokenType.Float);
            read = reader.GetDouble();

            var writer = new Utf8TomlWriter(buffer);
            writer.WriteStartTable();
            writer.WritePropertyName("a");
            writer.WriteFloat(1.5);
            writer.WriteEndTable();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        Assert.AreEqual(1.5, read);
        Assert.AreEqual("a = 1.5\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>
    /// Verifies that a byte order mark at the start of the document counts toward an error's byte offset but not toward
    /// its column.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenDocumentStartsWithByteOrderMark_ShouldNotCountItInTheColumn()
    {
        TomlFormatException afterValue = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("\uFEFFa = 1 x");
        });
        TomlFormatException atStart = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = Create("\uFEFF= 1");
        });

        Assert.AreEqual((1, 7, 9), (afterValue.LineNumber, afterValue.ColumnNumber, afterValue.Offset));
        Assert.AreEqual((1, 1, 3), (atStart.LineNumber, atStart.ColumnNumber, atStart.Offset));
    }

    /// <summary>
    /// Verifies that a syntax error is reported where it is even when invalid UTF-8 follows it.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenErrorPrecedesInvalidUtf8_ShouldReportTheEarlierError()
    {
        byte[] toml = [.. "a = 1 x\nb = \""u8, 0xC3, .. "(\"\n"u8];

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = new TomlDocumentReader(toml);
        });

        Assert.AreEqual((1, 7, 6), (ex.LineNumber, ex.ColumnNumber, ex.Offset));
    }

    /// <summary>
    /// Asserts where the error in the value of a document's one key is reported: on its line, at a column, whether the
    /// document ends with the value or goes on after it.
    /// </summary>
    /// <param name="value">The value, which starts at column 5.</param>
    /// <param name="column">The expected column.</param>
    private static void AssertValueErrorColumn(string value, int column)
    {
        foreach (string end in new[] { string.Empty, "\n", " # c\nc = 1\n" })
        {
            TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
            {
                _ = Create("a = 1\nb = " + value + end);
            });

            Assert.AreEqual(2, ex.LineNumber, "The line, with '" + end + "' after the value.");
            Assert.AreEqual(column, ex.ColumnNumber, "The column, with '" + end + "' after the value.");
            Assert.AreEqual(column + 5, ex.Offset, "The offset, with '" + end + "' after the value.");
        }
    }
}
