// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentReaderTests.PositionOnScalar.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the reader over a store of one scalar row and <see cref="TomlDocumentReader.PositionOnScalar" />: a value
/// read through it, after its row is written as a build would store it, reads as the same value read from a parsed
/// document, through every accessor a scalar converter calls.
/// </summary>
public sealed partial class TomlDocumentReaderTests
{
    /// <summary>
    /// Verifies that a reader positioned on a scalar row reads each kind of scalar as a parsed document's reader reads
    /// the same value: the token type and offset, the typed value, and the string with and without decoding.
    /// </summary>
    /// <param name="literal">The scalar's literal.</param>
    [TestMethod]
    [DataRow("\"basic\"", DisplayName = "basic string")]
    [DataRow("\"tab\\there \\u00e9\"", DisplayName = "basic string with escapes")]
    [DataRow("'lit\u00e9ral'", DisplayName = "literal string")]
    [DataRow("\"\"\"\nmulti\nline\"\"\"", DisplayName = "multi-line basic string")]
    [DataRow("\"\"", DisplayName = "empty string")]
    [DataRow("42", DisplayName = "integer")]
    [DataRow("0o17", DisplayName = "octal integer")]
    [DataRow("87.125", DisplayName = "float")]
    [DataRow("-inf", DisplayName = "negative infinity")]
    [DataRow("true", DisplayName = "true")]
    [DataRow("1979-05-27T00:32:00.999999-07:00", DisplayName = "offset date-time")]
    [DataRow("1979-05-27T07:32:00", DisplayName = "local date-time")]
    [DataRow("1979-05-27", DisplayName = "local date")]
    [DataRow("07:32:00.5", DisplayName = "local time")]
    public void PositionOnScalar_WhenRowIsAScalar_ShouldReadAsAParsedDocumentReads(string literal)
    {
        byte[] source = Encoding.UTF8.GetBytes("key = " + literal + "\n");
        var lexer = new Utf8TomlReader(source);
        _ = lexer.Read();
        _ = lexer.Read();
        var scalar = new TomlReaderRow[1];
        TomlDocumentBuilder.CreateScalarRow(ref lexer, out scalar[0]);
        var positioned = new TomlDocumentReader(scalar, source);
        positioned.PositionOnScalar();

        var parsed = new TomlDocumentReader(source);
        _ = parsed.Read();
        _ = parsed.Read();
        _ = parsed.Read();

        Assert.AreEqual(parsed.TokenType, positioned.TokenType);
        Assert.AreEqual(0, positioned.CurrentRowIndex);
        Assert.AreEqual(DescribeScalar(ref parsed), DescribeScalar(ref positioned));
    }

    /// <summary>
    /// Verifies that a reader over a store of one scalar row reports no token before it is positioned, and no further
    /// token after it.
    /// </summary>
    [TestMethod]
    public void PositionOnScalar_WhenReaderIsAskedForAnotherToken_ShouldReportTheEnd()
    {
        byte[] source = "key = 7\n"u8.ToArray();
        var lexer = new Utf8TomlReader(source);
        _ = lexer.Read();
        _ = lexer.Read();
        var scalar = new TomlReaderRow[1];
        TomlDocumentBuilder.CreateScalarRow(ref lexer, out scalar[0]);
        var reader = new TomlDocumentReader(scalar, source);

        Assert.AreEqual(TomlTokenType.None, reader.TokenType);
        reader.PositionOnScalar();
        Assert.AreEqual(TomlTokenType.Integer, reader.TokenType);
        Assert.AreEqual(7L, reader.GetInt64());
        Assert.AreEqual(0, reader.CurrentDepth);

        Assert.IsFalse(reader.Read());
        Assert.AreEqual(TomlTokenType.None, reader.TokenType);
    }

    /// <summary>
    /// Verifies that rewriting the one row and positioning the reader again reads the new value, as a flat read does
    /// for each value of a document.
    /// </summary>
    [TestMethod]
    public void PositionOnScalar_WhenRowIsRewritten_ShouldReadTheNewValue()
    {
        byte[] source = "a = \"one\"\nb = 2\nc = 3.5\n"u8.ToArray();
        var lexer = new Utf8TomlReader(source);
        TomlReaderRow[] scalar = new TomlReaderRow[1];
        var reader = new TomlDocumentReader(scalar, source);
        var values = new List<string>();
        while (lexer.Read())
        {
            if (lexer.TokenType == TomlTokenType.Key)
                continue;

            TomlDocumentBuilder.CreateScalarRow(ref lexer, out scalar[0]);
            reader.PositionOnScalar();
            values.Add(DescribeScalar(ref reader));
        }

        CollectionAssert.AreEqual(new[] { "String:one:one", "Integer:2", "Float:3.5" }, values);
    }

    /// <summary>
    /// Describes the scalar a reader is positioned on through the accessor its token type selects, and, for a string,
    /// through the undecoded view as well.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The description.</returns>
    private static string DescribeScalar(ref TomlDocumentReader reader) =>
        reader.TokenType switch
        {
            TomlTokenType.String => "String:" + reader.GetString() + ":" + (reader.TryGetUnescapedString(out ReadOnlySpan<byte> utf8) ? Encoding.UTF8.GetString(utf8) : "escaped"),
            TomlTokenType.Integer => "Integer:" + reader.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture),
            TomlTokenType.Float => "Float:" + reader.GetDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            TomlTokenType.Boolean => "Boolean:" + reader.GetBoolean(),
            TomlTokenType.OffsetDateTime => "OffsetDateTime:" + reader.GetDateTimeOffset().ToString("o", System.Globalization.CultureInfo.InvariantCulture),
            TomlTokenType.LocalDateTime => "LocalDateTime:" + reader.GetDateTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture) + reader.GetDateTime().Kind,
            TomlTokenType.LocalDate => "LocalDate:" + reader.GetDateOnly().ToString("o", System.Globalization.CultureInfo.InvariantCulture),
            TomlTokenType.LocalTime => "LocalTime:" + reader.GetTimeOnly().ToString("o", System.Globalization.CultureInfo.InvariantCulture),
            _ => reader.TokenType.ToString(),
        };
}
