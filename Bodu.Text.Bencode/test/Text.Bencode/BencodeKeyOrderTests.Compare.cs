// ---------------------------------------------------------------------------------------------------------------
// <copyright file="BencodeKeyOrderTests.Compare.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Bencode.Writer;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies <see cref="BencodeKeyOrder.Compare(string, string)" />.
/// </summary>
public partial class BencodeKeyOrderTests
{
    /// <summary>
    /// Verifies that texts whose order differs as UTF-16 and as UTF-8, or which differ only in their last characters,
    /// compare as their encodings do, in both argument orders.
    /// </summary>
    /// <param name="x">The first text.</param>
    /// <param name="y">The second text.</param>
    [TestMethod]
    [DataRow("", "\U0001F600")]
    [DataRow("￿", "\U0001F600")]
    [DataRow("a", "a\U0001F600x")]
    [DataRow("ab", "abc")]
    [DataRow("abc", "abd")]
    [DataRow("same", "same")]
    [DataRow("é", "é")]
    [DataRow("Z", "a")]
    public void Compare_WhenTextsGiven_ShouldOrderThemAsTheirEncodings(string x, string y)
    {
        Assert.AreEqual(CompareEncodings(x, y), Math.Sign(BencodeKeyOrder.Compare(x, y)));
        Assert.AreEqual(CompareEncodings(y, x), Math.Sign(BencodeKeyOrder.Compare(y, x)));
    }

    /// <summary>
    /// Verifies that texts holding unpaired surrogates, which encode as U+FFFD and so may encode alike, compare as their
    /// encodings do against surrogate pairs, the replacement character and the characters either side of it, in both
    /// argument orders.
    /// </summary>
    /// <remarks>
    /// The texts are written in code: an attribute argument is stored as UTF-8, which replaces an unpaired surrogate.
    /// </remarks>
    [TestMethod]
    public void Compare_WhenTextsHoldUnpairedSurrogates_ShouldOrderThemAsTheirEncodings()
    {
        (string X, string Y)[] pairs =
        [
            ("a\uD800", "a\uDC00"),
            ("a\uD800", "a�"),
            ("a\uD800", "a￾"),
            ("a\uD800", "a￼"),
            ("a\uD800", "a\U00010000"),
            ("\uD800", "\U00010000"),
            ("\uD800z", "\U00010000"),
            ("\uD800", "\U00010000"),
            ("\U0001F600", "\uD83D"),
            ("\uDC00", "\U0010FFFF"),
            (string.Empty, "\uD800"),
            ("\uD800\uD800", "\uD800"),
        ];

        for (int i = 0; i < pairs.Length; i++)
        {
            (string x, string y) = pairs[i];
            Assert.AreEqual(CompareEncodings(x, y), Math.Sign(BencodeKeyOrder.Compare(x, y)), $"pair {i}");
            Assert.AreEqual(CompareEncodings(y, x), Math.Sign(BencodeKeyOrder.Compare(y, x)), $"pair {i}, reversed");
        }
    }

    /// <summary>
    /// Verifies that texts whose encodings, together, fit the 256-byte stack buffer the comparison encodes them on (255
    /// bytes for a length of 125) and do not (257 bytes for 126) compare as their encodings do.
    /// </summary>
    /// <param name="length">The length, in characters, of the text before the surrogate that sends the comparison to
    /// the encodings.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(125)]
    [DataRow(126)]
    [DataRow(400)]
    public void Compare_WhenEncodingsStraddleTheStackBuffer_ShouldOrderThemAsTheirEncodings(int length)
    {
        string prefix = new('p', length - 1);
        string x = prefix + "\uD800";
        string y = prefix + "𐀀";

        Assert.AreEqual(CompareEncodings(x, y), Math.Sign(BencodeKeyOrder.Compare(x, y)));
        Assert.AreEqual(CompareEncodings(y, x), Math.Sign(BencodeKeyOrder.Compare(y, x)));
    }

    /// <summary>
    /// Verifies that seeded random texts drawn from ASCII, the upper Basic Multilingual Plane, surrogate pairs and
    /// unpaired surrogates compare as their encodings do.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Compare_WhenSeededRandomTexts_ShouldOrderThemAsTheirEncodings()
    {
        var random = new Random(20261129);
        for (int i = 0; i < 20_000; i++)
        {
            string x = RandomText(random);
            string y = random.Next(4) == 0 ? x + RandomText(random) : RandomText(random);

            Assert.AreEqual(CompareEncodings(x, y), Math.Sign(BencodeKeyOrder.Compare(x, y)), $"'{Escape(x)}' against '{Escape(y)}'");
        }
    }

    /// <summary>
    /// Builds a short random text whose characters are drawn from the ranges whose UTF-16 and UTF-8 orders differ.
    /// </summary>
    /// <param name="random">The random source.</param>
    /// <returns>The text.</returns>
    private static string RandomText(Random random)
    {
        var text = new StringBuilder();
        int length = random.Next(5);
        for (int i = 0; i < length; i++)
        {
            switch (random.Next(6))
            {
                case 0: text.Append((char)random.Next('a', 'd')); break;
                case 1: text.Append((char)random.Next(0xE000, 0x10000)); break;
                case 2: text.Append(char.ConvertFromUtf32(random.Next(0x10000, 0x10010))); break;
                case 3: text.Append((char)random.Next(0xD800, 0xDC00)); break;
                case 4: text.Append((char)random.Next(0xDC00, 0xE000)); break;
                default: text.Append('�'); break;
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Escapes a text's characters as their code units, for an assertion message.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The escaped text.</returns>
    private static string Escape(string text) =>
        string.Concat(text.Select(static c => $"\\u{(int)c:X4}"));
}
