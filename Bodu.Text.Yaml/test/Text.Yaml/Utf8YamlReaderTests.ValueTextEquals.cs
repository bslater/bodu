// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.ValueTextEquals.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="Utf8YamlReader.ValueTextEquals(System.ReadOnlySpan{byte})" /> property-name comparison.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>Verifies that a property name can be compared against UTF-8 text.</summary>
    [TestMethod]
    public void ValueTextEquals_WhenPropertyName_ShouldMatch()
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes("host: localhost\n"));

        Assert.IsTrue(reader.Read()); // StartMapping
        Assert.IsTrue(reader.Read()); // PropertyName
        Assert.AreEqual(YamlTokenType.PropertyName, reader.TokenType);
        Assert.IsTrue(reader.ValueTextEquals("host"u8));
        Assert.IsFalse(reader.ValueTextEquals("port"u8));
    }

    /// <summary>
    /// Verifies that text that is not valid UTF-8 is compared as the characters it decodes to, replacement characters
    /// included, so that it equals a property name those characters spell and no other.
    /// </summary>
    /// <param name="key">The property name as the document writes it.</param>
    /// <param name="text">The bytes compared with it, as hexadecimal.</param>
    /// <param name="expected">Whether the bytes equal the property name.</param>
    [TestMethod]
    [DataRow("\"\\uFFFD\"", "FF", true, DisplayName = "a lone byte and the replacement character")]
    [DataRow("\"a\\uFFFDb\"", "61C062", true, DisplayName = "an overlong sequence between letters")]
    [DataRow("\"\\uFFFD\\uFFFD\"", "FF", false, DisplayName = "one replacement character against two")]
    [DataRow("x", "FF", false, DisplayName = "a replacement character against a letter")]
    [DataRow("\"\\uFFFD\"", "EFBFBD", true, DisplayName = "the replacement character written as UTF-8")]
    public void ValueTextEquals_WhenTextIsInvalidUtf8_ShouldCompareItsDecodedCharacters(string key, string text, bool expected)
    {
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(key + ": 1\n"));
        _ = reader.Read();
        _ = reader.Read();

        Assert.AreEqual(expected, reader.ValueTextEquals(Convert.FromHexString(text)));
    }

    /// <summary>
    /// Verifies that a property name whose text had to be decoded, from escapes or folded lines, compares as its decoded
    /// text.
    /// </summary>
    [TestMethod]
    public void ValueTextEquals_WhenPropertyNameWasDecoded_ShouldMatchTheDecodedText()
    {
        var reader = new Utf8YamlReader("{\"h\\x6Fst\": 1, ? multi\n line : 2}"u8);
        _ = reader.Read();
        _ = reader.Read();
        bool first = reader.ValueTextEquals("host"u8);
        _ = reader.Read();
        _ = reader.Read();
        bool second = reader.ValueTextEquals("multi line"u8);

        Assert.IsTrue(first && second);
    }
}
