// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.PropertyNameEquals.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="Utf8YamlReader.PropertyNameEquals(ReadOnlySpan{byte})" />, the byte comparison of a property
/// name with a member's UTF-8 name.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>
    /// Verifies that a property name equals exactly the UTF-8 bytes of its decoded text, whether the text was written as
    /// it is or with escapes, and no other bytes.
    /// </summary>
    [TestMethod]
    public void PropertyNameEquals_WhenComparedWithUtf8Names_ShouldMatchOnlyTheDecodedName()
    {
        var reader = new Utf8YamlReader("\"na\\x6De\": 1\n"u8);
        _ = reader.Read();
        _ = reader.Read();

        bool[] results =
        [
            reader.PropertyNameEquals("name"u8),
            reader.PropertyNameEquals("na\\x6De"u8),
            reader.PropertyNameEquals("nam"u8),
            reader.PropertyNameEquals("names"u8),
            reader.PropertyNameEquals("Name"u8),
        ];

        CollectionAssert.AreEqual(new[] { true, false, false, false, false }, results);
    }

    /// <summary>
    /// Verifies that, unlike <see cref="Utf8YamlReader.ValueTextEquals(ReadOnlySpan{byte})" />, text that is not valid
    /// UTF-8 never equals a property name, even one that its replacement characters would spell.
    /// </summary>
    [TestMethod]
    public void PropertyNameEquals_WhenTextIsInvalidUtf8_ShouldReturnFalse()
    {
        var reader = new Utf8YamlReader("\"\\uFFFD\": 1\n"u8);
        _ = reader.Read();
        _ = reader.Read();

        Assert.IsFalse(reader.PropertyNameEquals([0xFF]));
    }

    /// <summary>
    /// Verifies that the comparison is false on any token but a property name, including a string scalar of the same
    /// text.
    /// </summary>
    [TestMethod]
    public void PropertyNameEquals_WhenNotOnAPropertyName_ShouldReturnFalse()
    {
        var reader = new Utf8YamlReader("key: key\n"u8);
        _ = reader.Read();
        _ = reader.Read();
        _ = reader.Read();

        Assert.AreEqual(YamlTokenType.String, reader.TokenType);
        Assert.IsFalse(reader.PropertyNameEquals("key"u8));
    }
}
