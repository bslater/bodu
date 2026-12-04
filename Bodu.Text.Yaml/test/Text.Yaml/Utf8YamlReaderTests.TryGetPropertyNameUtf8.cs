// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.TryGetPropertyNameUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="Utf8YamlReader.TryGetPropertyNameUtf8(out ReadOnlySpan{byte})" />, through which the serializer
/// matches a member's name on a property name's UTF-8 bytes without a string.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>
    /// Verifies that every property name, whether its text is its source as written or had to be decoded, gives the
    /// UTF-8 bytes that <see cref="Utf8YamlReader.GetString" /> decodes to the name.
    /// </summary>
    [TestMethod]
    public void TryGetPropertyNameUtf8_WhenOnAPropertyName_ShouldGiveTheBytesOfTheName()
    {
        const string Yaml = "plain: 1\n'single''quoted': 2\n\"esc\\u00e9\\tx\": 3\n? folded\n  key\n: 4\nflow: {inner: 5, \"q\\x41\": 6}\nbase: &b {m: 7}\nmerged: {<<: *b, own: 8}\n\"\": 9\n";
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(Yaml));
        var names = new List<string>();
        while (reader.Read())
        {
            if (reader.TokenType != YamlTokenType.PropertyName)
                continue;

            Assert.IsTrue(reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8));
            string name = reader.GetString();
            Assert.AreEqual(name, Encoding.UTF8.GetString(utf8));
            names.Add(name);
        }

        CollectionAssert.AreEqual(
            new[] { "plain", "single'quoted", "escé\tx", "folded key", "flow", "inner", "qA", "base", "m", "merged", "own", "m", string.Empty },
            names);
    }

    /// <summary>
    /// Verifies that the reader gives no property name before its first token, on a scalar, or on a container's start or
    /// end token.
    /// </summary>
    [TestMethod]
    public void TryGetPropertyNameUtf8_WhenNotOnAPropertyName_ShouldReturnFalse()
    {
        var reader = new Utf8YamlReader("key: value\nseq: [1]\n"u8);
        var results = new List<bool> { reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> before) && before.IsEmpty };
        while (reader.Read())
        {
            if (reader.TokenType != YamlTokenType.PropertyName)
                results.Add(reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8) || !utf8.IsEmpty);
        }

        CollectionAssert.AreEqual(new[] { false, false, false, false, false, false, false }, results);
    }
}
