// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatHashTests.Ascii.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class FlatHashTests
{
    /// <summary>
    /// Verifies that, ignoring case, texts of every length to forty that differ only in the case of their letters hash
    /// alike, each length on either side of the eight-byte blocks the hash reads.
    /// </summary>
    [TestMethod]
    public void Ascii_WhenTextsDifferOnlyInCase_ForIgnoreCase_ShouldHashAlike()
    {
        var random = new Random(Seed);
        for (int length = 0; length <= 40; length++)
        {
            for (int sample = 0; sample < 50; sample++)
            {
                byte[] text = RandomAscii(random, length);
                byte[] other = (byte[])text.Clone();
                for (int i = 0; i < other.Length; i++)
                {
                    if (random.Next(2) == 0 && char.IsAsciiLetter((char)other[i]))
                        other[i] ^= 0x20;
                }

                Assert.IsTrue(Ascii.EqualsIgnoreCase(text, other));
                Assert.AreEqual(FlatHash.Ascii(text, ignoreCase: true), FlatHash.Ascii(other, ignoreCase: true), $"length {length}: {Convert.ToHexString(text)} and {Convert.ToHexString(other)}");
            }
        }
    }

    /// <summary>
    /// Verifies that equal texts hash alike, whether compared ordinally or ignoring case, wherever their bytes lie.
    /// </summary>
    [TestMethod]
    public void Ascii_WhenTextsAreEqual_ShouldHashAlike()
    {
        var random = new Random(Seed);
        for (int length = 0; length <= 40; length++)
        {
            byte[] text = RandomAscii(random, length);
            byte[] padded = [0x20, .. text, 0x7E];

            Assert.AreEqual(FlatHash.Ascii(text, ignoreCase: false), FlatHash.Ascii(padded.AsSpan(1, length), ignoreCase: false));
            Assert.AreEqual(FlatHash.Ascii(text, ignoreCase: true), FlatHash.Ascii(padded.AsSpan(1, length), ignoreCase: true));
        }
    }

    /// <summary>
    /// Verifies that distinct random texts of four to twenty-four characters rarely share a hash, fewer than one in a
    /// thousand of them, so that a lookup over the hash stays a lookup.
    /// </summary>
    /// <param name="ignoreCase"><see langword="true" /> to hash ignoring case; otherwise, ordinally.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Ascii_WhenTextsDiffer_ShouldRarelyCollide(bool ignoreCase)
    {
        var random = new Random(Seed);
        var texts = new HashSet<string>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var hashes = new HashSet<int>();
        while (texts.Count < 20_000)
        {
            byte[] text = RandomAscii(random, 4 + random.Next(21));
            if (texts.Add(Encoding.ASCII.GetString(text)))
                hashes.Add(FlatHash.Ascii(text, ignoreCase));
        }

        Assert.IsGreaterThan(texts.Count - 20, hashes.Count, $"{texts.Count - hashes.Count} collisions");
    }
}
