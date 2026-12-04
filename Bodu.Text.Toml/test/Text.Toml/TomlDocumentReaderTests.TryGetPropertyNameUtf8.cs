// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentReaderTests.TryGetPropertyNameUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlDocumentReader.TryGetPropertyNameUtf8" />, through which a binder matches a property name by
/// its UTF-8 bytes without decoding it.
/// </summary>
public sealed partial class TomlDocumentReaderTests
{
    /// <summary>
    /// Verifies that on a property name the method returns the UTF-8 encoding of the text the property name decodes to,
    /// however the key is spelled - bare, basic, literal, escaped, empty, non-ASCII, or a segment of a dotted key or of
    /// a header - for a reader that owns its store and for one that walks the parse's pooled buffers.
    /// </summary>
    /// <param name="toml">The document, whose first key is the one checked.</param>
    /// <param name="expected">The text the key decodes to.</param>
    /// <param name="pooled">Whether the reader walks the parse's pooled buffers.</param>
    [TestMethod]
    [DataRow("name = 1\n", "name", false, DisplayName = "bare")]
    [DataRow("\"quoted key\" = 1\n", "quoted key", false, DisplayName = "basic")]
    [DataRow("'C:\\path' = 1\n", "C:\\path", false, DisplayName = "literal")]
    [DataRow("\"tab\\there\\u00e9\" = 1\n", "tab\there\u00e9", false, DisplayName = "escaped")]
    [DataRow("\"\" = 1\n", "", false, DisplayName = "empty")]
    [DataRow("\"\u00e9t\u00e9 \U0001F600\" = 1\n", "\u00e9t\u00e9 \U0001F600", false, DisplayName = "non-ASCII")]
    [DataRow("outer.inner = 1\n", "outer", false, DisplayName = "dotted")]
    [DataRow("[\"h\\u0065ader\".x]\ny = 1\n", "header", false, DisplayName = "header")]
    [DataRow("name = 1\n", "name", true, DisplayName = "bare, pooled")]
    [DataRow("\"tab\\there\\u00e9\" = 1\n", "tab\there\u00e9", true, DisplayName = "escaped, pooled")]
    [DataRow("\"\" = 1\n", "", true, DisplayName = "empty, pooled")]
    [DataRow("[\"h\\u0065ader\".x]\ny = 1\n", "header", true, DisplayName = "header, pooled")]
    public void TryGetPropertyNameUtf8_WhenOnPropertyName_ShouldReturnTheUtf8OfTheName(string toml, string expected, bool pooled)
    {
        var reader = new TomlDocumentReader(Encoding.UTF8.GetBytes(toml), default, recordKeyOffsets: false, pooled);
        try
        {
            Assert.IsTrue(reader.Read());
            Assert.IsTrue(reader.Read());
            Assert.AreEqual(TomlTokenType.PropertyName, reader.TokenType);

            Assert.IsTrue(reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8Name));
            Assert.AreEqual(expected, Encoding.UTF8.GetString(utf8Name));
            Assert.AreEqual(expected, reader.GetString());
        }
        finally
        {
            reader.Release();
        }
    }

    /// <summary>
    /// Verifies that the method returns <see langword="false" /> and an empty span on every token that is not a
    /// property name: before the first token, a table or array start or end, every scalar, and after the last token.
    /// </summary>
    [TestMethod]
    public void TryGetPropertyNameUtf8_WhenNotOnPropertyName_ShouldReturnFalse()
    {
        TomlDocumentReader reader = Create("s = \"x\"\na = [1, 2.5, true, 1979-05-27, 07:32:00, 1979-05-27T07:32:00, 1979-05-27T07:32:00Z]\n[t]\n");
        var kinds = new List<TomlTokenType>();

        Assert.IsFalse(reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> before));
        Assert.AreEqual(0, before.Length);
        while (reader.Read())
        {
            if (reader.TokenType == TomlTokenType.PropertyName)
                continue;

            kinds.Add(reader.TokenType);
            Assert.IsFalse(reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8Name), reader.TokenType.ToString());
            Assert.AreEqual(0, utf8Name.Length);
        }

        Assert.IsFalse(reader.TryGetPropertyNameUtf8(out _));
        CollectionAssert.IsSubsetOf(
            new[] { TomlTokenType.StartTable, TomlTokenType.EndTable, TomlTokenType.StartArray, TomlTokenType.EndArray, TomlTokenType.String, TomlTokenType.Integer, TomlTokenType.Float, TomlTokenType.Boolean, TomlTokenType.LocalDate, TomlTokenType.LocalTime, TomlTokenType.LocalDateTime, TomlTokenType.OffsetDateTime },
            kinds);
    }

    /// <summary>
    /// Verifies that every property name of a document of repeated keys reads back as the same bytes as its decoded
    /// text, through a pooled reader that decodes no key it is not asked for.
    /// </summary>
    [TestMethod]
    public void TryGetPropertyNameUtf8_WhenKeysRepeat_ShouldMatchEveryDecodedName()
    {
        var toml = new StringBuilder();
        for (int i = 0; i < 50; i++)
            toml.Append("[[rows]]\nid = ").Append(i).Append("\n\"n\\u00e4me\" = 'x'\nsub.leaf = true\n");

        var reader = new TomlDocumentReader(Encoding.UTF8.GetBytes(toml.ToString()), default, recordKeyOffsets: false, pooled: true);
        try
        {
            int names = 0;
            while (reader.Read())
            {
                if (reader.TokenType != TomlTokenType.PropertyName)
                    continue;

                Assert.IsTrue(reader.TryGetPropertyNameUtf8(out ReadOnlySpan<byte> utf8Name));
                Assert.IsTrue(utf8Name.SequenceEqual(Encoding.UTF8.GetBytes(reader.GetString())));
                names++;
            }

            Assert.AreEqual(1 + (50 * 4), names);
        }
        finally
        {
            reader.Release();
        }
    }
}
