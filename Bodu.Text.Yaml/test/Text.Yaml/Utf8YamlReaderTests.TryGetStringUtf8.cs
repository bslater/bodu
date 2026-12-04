// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.TryGetStringUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="Utf8YamlReader.TryGetStringUtf8(out ReadOnlySpan{byte})" />, which gives a string scalar's
/// UTF-8 bytes without a string.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>
    /// Verifies that every string scalar, in every style, gives the UTF-8 bytes that
    /// <see cref="Utf8YamlReader.GetString" /> decodes to its value.
    /// </summary>
    [TestMethod]
    public void TryGetStringUtf8_WhenOnAStringScalar_ShouldGiveTheBytesOfTheValue()
    {
        const string Yaml = "- plain words\n- 'it''s'\n- \"tab\\tand \\u00e9\"\n- folded\n  over lines\n- |\n  literal\n   block\n- >-\n  folded\n  block\n- !!str 42\n- ''\n";
        var reader = new Utf8YamlReader(Encoding.UTF8.GetBytes(Yaml));
        var values = new List<string>();
        while (reader.Read())
        {
            if (reader.TokenType != YamlTokenType.String)
                continue;

            Assert.IsTrue(reader.TryGetStringUtf8(out ReadOnlySpan<byte> utf8));
            string value = reader.GetString();
            Assert.AreEqual(value, Encoding.UTF8.GetString(utf8));
            values.Add(value);
        }

        CollectionAssert.AreEqual(
            new[] { "plain words", "it's", "tab\tand \u00e9", "folded over lines", "literal\n block\n", "folded block", "42", string.Empty },
            values);
    }

    /// <summary>
    /// Verifies that the reader gives no string bytes on a property name, a scalar of another kind, or a container token.
    /// </summary>
    [TestMethod]
    public void TryGetStringUtf8_WhenNotOnAStringScalar_ShouldReturnFalse()
    {
        var reader = new Utf8YamlReader("key: 1\nflag: true\nnone: null\nseq: [x]\n"u8);
        int strings = 0;
        int others = 0;
        while (reader.Read())
        {
            if (reader.TryGetStringUtf8(out _))
                strings++;
            else
                others++;
        }

        Assert.AreEqual(1, strings);
        Assert.AreEqual(11, others);
    }
}
