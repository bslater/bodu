// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentBuilderTests.CreateScalarRow.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlDocumentBuilder.CreateScalarRow" />: the row it creates for each kind of scalar token is the
/// row a build stores for the same token, but for the key and the sibling link the build gives it.
/// </summary>
public sealed partial class TomlDocumentBuilderTests
{
    /// <summary>
    /// Verifies that the row created for a scalar token holds what the row a build stores for the same token holds: its
    /// kind, token type, packed value, offset, flags and depth.
    /// </summary>
    /// <param name="literal">The scalar's literal.</param>
    [TestMethod]
    [DataRow("\"basic\"", DisplayName = "basic string")]
    [DataRow("\"tab\\there\"", DisplayName = "basic string with escapes")]
    [DataRow("'literal'", DisplayName = "literal string")]
    [DataRow("\"\"\"\nmulti\nline\"\"\"", DisplayName = "multi-line basic string")]
    [DataRow("'''\nraw\n'''", DisplayName = "multi-line literal string")]
    [DataRow("\"\"", DisplayName = "empty string")]
    [DataRow("42", DisplayName = "integer")]
    [DataRow("-9223372036854775808", DisplayName = "smallest integer")]
    [DataRow("0x1F", DisplayName = "hexadecimal integer")]
    [DataRow("1_000", DisplayName = "integer with separators")]
    [DataRow("87.125", DisplayName = "float")]
    [DataRow("-0.0", DisplayName = "negative zero")]
    [DataRow("1e400", DisplayName = "float beyond the range")]
    [DataRow("inf", DisplayName = "infinity")]
    [DataRow("nan", DisplayName = "not a number")]
    [DataRow("true", DisplayName = "true")]
    [DataRow("false", DisplayName = "false")]
    [DataRow("1979-05-27T07:32:00Z", DisplayName = "offset date-time in UTC")]
    [DataRow("1979-05-27T00:32:00.999999-07:00", DisplayName = "offset date-time behind UTC")]
    [DataRow("1979-05-27T07:32:00", DisplayName = "local date-time")]
    [DataRow("1979-05-27", DisplayName = "local date")]
    [DataRow("07:32:00.5", DisplayName = "local time")]
    public void CreateScalarRow_WhenTokenIsAScalar_ShouldCreateTheRowABuildStores(string literal)
    {
        byte[] source = Encoding.UTF8.GetBytes("key = " + literal + "\n");
        var lexer = new Utf8TomlReader(source);
        _ = lexer.Read();
        _ = lexer.Read();
        TomlReaderRow created = TomlDocumentBuilder.CreateScalarRow(ref lexer);

        var builder = new TomlDocumentBuilder(TomlSpecVersion.V1_0, TomlLimits.AbsoluteMaxDepth);
        builder.Build(source, decodeKeys: false, recordKeyOffsets: false);
        TomlReaderRow stored = builder.Rows[builder.Rows[0].FirstChild];

        Assert.AreEqual(TomlReaderNodeKind.Scalar, created.Kind);
        Assert.AreEqual(stored.Kind, created.Kind);
        Assert.AreEqual(stored.TokenType, created.TokenType);
        Assert.AreEqual(stored.ScalarBits, created.ScalarBits);
        Assert.AreEqual(stored.ScalarOffsetMinutes, created.ScalarOffsetMinutes);
        Assert.AreEqual(stored.Offset, created.Offset);
        Assert.AreEqual(stored.Flags, created.Flags);
        Assert.AreEqual(stored.Depth, created.Depth);
        Assert.AreEqual(-1, created.NextSibling);
        Assert.AreEqual(0, created.KeyStart);
        Assert.AreEqual(0, created.KeyLength);
    }

    /// <summary>
    /// Verifies that a token that is not a scalar is read as a local time, which throws
    /// <see cref="InvalidOperationException" />, as the build reads one.
    /// </summary>
    [TestMethod]
    public void CreateScalarRow_WhenTokenIsNotAScalar_ShouldThrowInvalidOperationException()
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var lexer = new Utf8TomlReader("key = [1]\n"u8);
            _ = lexer.Read();
            _ = lexer.Read();
            _ = TomlDocumentBuilder.CreateScalarRow(ref lexer);
        });
    }
}
