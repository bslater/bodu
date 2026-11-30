// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.BareKeys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the reading of key segments in key paths and header paths on either side of the end of the buffer: a bare
/// key that ends before it, one that reaches it in a final block and in a block that is not final, quoted keys, keys
/// of every length the scan tests in words, and the absence of a key.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that a document whose keys end before, or at, the end of the buffer reads as the token sequence, with
    /// each key's position, and the number of bytes consumed, that pin how keys are read.
    /// </summary>
    /// <param name="toml">The document, with <c>|nf</c> appended to read it as a block that is not final.</param>
    /// <param name="expected">The token sequence.</param>
    /// <param name="consumed">The number of bytes the reader consumes.</param>
    [TestMethod]
    [DataRow("ab = 1\n|nf", "Key(ab!)@0:1:1 Integer(1)", 7, DisplayName = "key before the end of a block that is not final")]
    [DataRow("a|nf", "", 0, DisplayName = "one-byte key at the end of a block that is not final")]
    [DataRow("ab|nf", "", 0, DisplayName = "key at the end of a block that is not final")]
    [DataRow("ab |nf", "", 0, DisplayName = "key and a blank at the end of a block that is not final")]
    [DataRow("ab=|nf", "Key(ab!)@0:1:1", 3, DisplayName = "key and an equals sign at the end of a block that is not final")]
    [DataRow("a.|nf", "Key(a)@0:1:1", 2, DisplayName = "key and a dot at the end of a block that is not final")]
    [DataRow("[a|nf", "TableHeader", 1, DisplayName = "header key at the end of a block that is not final")]
    [DataRow("[a]", "TableHeader Key(a!)@1:1:2", 3, DisplayName = "header key before the bracket")]
    [DataRow("[[a.b]]", "ArrayTableHeader Key(a)@2:1:3 Key(b!)@4:1:5", 7, DisplayName = "array-of-tables header path")]
    [DataRow("a.b.c = 1", "Key(a)@0:1:1 Key(b)@2:1:3 Key(c!)@4:1:5 Integer(1)", 9, DisplayName = "dotted key")]
    [DataRow(" \t a . b = 1", "Key(a)@3:1:4 Key(b!)@7:1:8 Integer(1)", 12, DisplayName = "blanks around the segments")]
    [DataRow("\"a b\" = 1", "Key(a b!)@0:1:1 Integer(1)", 9, DisplayName = "basic-quoted key")]
    [DataRow("'lit' = 1", "Key(lit!)@0:1:1 Integer(1)", 9, DisplayName = "literal-quoted key")]
    [DataRow("a-_9Z = 1", "Key(a-_9Z!)@0:1:1 Integer(1)", 9, DisplayName = "every kind of bare-key byte")]
    [DataRow("x = 1\n[t.u]\nb.c = 2", "Key(x!)@0:1:1 Integer(1) TableHeader Key(t)@7:2:2 Key(u!)@9:2:4 Key(b)@12:3:1 Key(c!)@14:3:3 Integer(2)", 19, DisplayName = "keys on later lines")]
    public void Read_WhenKeyEndsEitherSideOfTheEndOfTheBuffer_ShouldReadThePinnedTokens(string toml, string expected, int consumed)
    {
        bool final = !toml.EndsWith("|nf", StringComparison.Ordinal);
        byte[] source = Encoding.UTF8.GetBytes(final ? toml : toml[..^3]);
        var reader = new Utf8TomlReader(source, final, new TomlReaderState());
        var tokens = new List<string>();
        while (reader.Read())
            tokens.Add(DescribeKeyToken(ref reader));

        Assert.AreEqual(expected, string.Join(" ", tokens));
        Assert.AreEqual(consumed, reader.BytesConsumed);
    }

    /// <summary>
    /// Verifies that a key path or header path that ends at the end of the final block, or holds a byte no key may,
    /// is rejected with the pinned message and position, after the tokens read before the error.
    /// </summary>
    /// <param name="toml">The document.</param>
    /// <param name="before">The tokens read before the error.</param>
    /// <param name="message">The name of the expected message's resource.</param>
    /// <param name="column">The expected 1-based column of the error.</param>
    [TestMethod]
    [DataRow("a", "", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedEquals), 2, DisplayName = "one-byte key at the end")]
    [DataRow("abcdefghijklmnopq", "", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedEquals), 18, DisplayName = "seventeen-byte key at the end")]
    [DataRow("ab ", "", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedEquals), 4, DisplayName = "key and a blank at the end")]
    [DataRow("ab=", "Key(ab!)@0:1:1", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedValue), 4, DisplayName = "key and an equals sign at the end")]
    [DataRow("[a", "TableHeader", nameof(TomlResourceStrings.Format_Invalid_TomlUnterminatedTable), 3, DisplayName = "header key at the end")]
    [DataRow("[a.b", "TableHeader Key(a)@1:1:2", nameof(TomlResourceStrings.Format_Invalid_TomlUnterminatedTable), 5, DisplayName = "header path at the end")]
    [DataRow("= 1", "", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedKey), 1, DisplayName = "no key")]
    [DataRow("a$ = 1", "", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedEquals), 2, DisplayName = "byte no key may hold")]
    [DataRow("a.", "Key(a)@0:1:1", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedKey), 3, DisplayName = "dot at the end")]
    [DataRow("[a.", "TableHeader Key(a)@1:1:2", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedKey), 4, DisplayName = "header dot at the end")]
    [DataRow("a\r\n= 1", "", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedEquals), 2, DisplayName = "newline after the key")]
    [DataRow("aé = 1", "", nameof(TomlResourceStrings.Format_Invalid_TomlExpectedEquals), 2, DisplayName = "non-ASCII byte in the key")]
    public void Read_WhenKeyPathIsMalformed_ShouldThrowThePinnedError(string toml, string before, string message, int column)
    {
        var tokens = new List<string>();
        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            Utf8TomlReader reader = Create(toml);
            while (reader.Read())
                tokens.Add(DescribeKeyToken(ref reader));
        });

        Assert.AreEqual(before, string.Join(" ", tokens));
        Assert.AreEqual(TomlResourceStrings.ResourceManager.GetString(message, TomlResourceStrings.Culture), ex.Message);
        Assert.AreEqual(1, ex.LineNumber);
        Assert.AreEqual(column, ex.ColumnNumber);
    }

    /// <summary>
    /// Verifies that bare keys of every length from one byte to past the word-at-a-time scan's limit read whole, in a
    /// key path and in a header path.
    /// </summary>
    [TestMethod]
    public void Read_WhenBareKeyIsOfAnyLength_ShouldReadItWhole()
    {
        for (int length = 1; length <= 40; length++)
        {
            string key = new string('k', length - 1) + (char)('a' + (length % 26));
            Utf8TomlReader reader = Create("[" + key + "]\n" + key + " = 1\n");
            Assert.IsTrue(reader.Read());
            Assert.IsTrue(reader.Read());
            Assert.AreEqual(key, reader.GetString(), $"Header key of {length} bytes.");
            Assert.AreEqual(1, reader.TokenStartIndex);
            Assert.IsTrue(reader.Read());
            Assert.AreEqual(key, reader.GetString(), $"Key of {length} bytes.");
            Assert.AreEqual(length + 3, reader.TokenStartIndex);
            Assert.IsTrue(reader.IsFinalKeySegment);
        }
    }

    /// <summary>
    /// Verifies that a key cut by the end of a block that is not final is left, with the line end before it, for the
    /// next block, and is read whole by the reader resumed with the rest of it.
    /// </summary>
    [TestMethod]
    public void Read_WhenKeyIsCutByTheEndOfANonFinalBlock_ShouldReadItWholeOnResuming()
    {
        byte[] first = "a = 1\nlongkey"u8.ToArray();
        var reader = new Utf8TomlReader(first, isFinalBlock: false, new TomlReaderState());
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.IsFalse(reader.Read());
        Assert.AreEqual(5, reader.BytesConsumed);

        byte[] rest = [.. first[5..], .. "name = 2\n"u8.ToArray()];
        var next = new Utf8TomlReader(rest, isFinalBlock: true, reader.CurrentState);
        Assert.IsTrue(next.Read());
        Assert.AreEqual("longkeyname", next.GetString());
        Assert.AreEqual(2, next.LineNumber);
        Assert.AreEqual(1, next.ColumnNumber);
        Assert.IsTrue(next.Read());
        Assert.AreEqual(2L, next.GetInt64());
    }

    /// <summary>
    /// Describes a token of a key test: a key with its final-segment mark, its start, line and column; an integer with
    /// its value; any other token by its type.
    /// </summary>
    /// <param name="reader">The reader positioned on the token.</param>
    /// <returns>The description.</returns>
    private static string DescribeKeyToken(ref Utf8TomlReader reader) =>
        reader.TokenType switch
        {
            TomlTokenType.Key => "Key(" + reader.GetString() + (reader.IsFinalKeySegment ? "!" : string.Empty) + ")@"
                + reader.TokenStartIndex.ToString(CultureInfo.InvariantCulture) + ":" + reader.LineNumber.ToString(CultureInfo.InvariantCulture)
                + ":" + reader.ColumnNumber.ToString(CultureInfo.InvariantCulture),
            TomlTokenType.Integer => "Integer(" + reader.GetInt64().ToString(CultureInfo.InvariantCulture) + ")",
            _ => reader.TokenType.ToString(),
        };
}
