// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8DotEnvReaderTests.DecodedValue.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

using Bodu.Test.Kat;

namespace Bodu.Text.DotEnv.Reader;

public partial class Utf8DotEnvReaderTests
{
    /// <summary>
    /// Verifies that, for every value of every corpus document, the decoded value is the text the reader returns when the
    /// raw bytes are not that text, and is <see langword="null" /> only when the raw bytes decode to it, so that a binder
    /// that parses the raw bytes binds what <see cref="Utf8DotEnvReader.GetString" /> returns.
    /// </summary>
    [TestMethod]
    public void DecodedValue_WhenValueIsRead_ShouldBeTheTextUnlessTheRawBytesAreIt()
    {
        foreach (object[] row in DotEnvCorpusData)
        {
            var kat = (ValidKat<string, string[][]>)row[0];
            var reader = new Utf8DotEnvReader(Encoding.UTF8.GetBytes(kat.Input));

            while (reader.Read())
            {
                if (reader.TokenType != DotEnvTokenType.String)
                    continue;

                string text = reader.GetString();
                Assert.AreEqual(text, reader.DecodedValue ?? Encoding.UTF8.GetString(reader.ValueSpan), kat.Name);
            }
        }
    }

    /// <summary>
    /// Verifies that a value with an escape sequence is given its decoded text, and a plain value none.
    /// </summary>
    [TestMethod]
    public void DecodedValue_WhenValueHasAnEscape_ShouldHoldTheDecodedText()
    {
        var reader = new Utf8DotEnvReader("PLAIN=abc\nESCAPED=\"a\\nb\"\n"u8);
        var decoded = new List<string?>();

        while (reader.Read())
        {
            if (reader.TokenType == DotEnvTokenType.String)
                decoded.Add(reader.DecodedValue);
        }

        CollectionAssert.AreEqual(new string?[] { null, "a\nb" }, decoded);
    }
}
