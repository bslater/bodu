// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatHashTests.TryAscii.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class FlatHashTests
{
    /// <summary>
    /// Verifies that, for ASCII texts of every length to forty, each length on either side of the eight-byte blocks the
    /// hash reads, the hash is reported ASCII and given the hash <see cref="FlatHash.Ascii" /> gives it with case.
    /// </summary>
    [TestMethod]
    public void TryAscii_WhenTextIsAscii_ShouldGiveTheOrdinalHash()
    {
        var random = new Random(Seed);
        for (int length = 0; length <= 40; length++)
        {
            for (int sample = 0; sample < 50; sample++)
            {
                byte[] text = RandomAscii(random, length);

                Assert.IsTrue(FlatHash.TryAscii(text, out int hash), Convert.ToHexString(text));
                Assert.AreEqual(FlatHash.Ascii(text, ignoreCase: false), hash, Convert.ToHexString(text));
            }
        }
    }

    /// <summary>
    /// Verifies that a text with one byte beyond ASCII, at every position of every length to forty, the last bytes of a
    /// text that the hash reads twice included, is reported as not ASCII.
    /// </summary>
    [TestMethod]
    public void TryAscii_WhenOneByteIsBeyondAscii_ShouldReportTheTextNotAscii()
    {
        var random = new Random(Seed);
        for (int length = 1; length <= 40; length++)
        {
            for (int position = 0; position < length; position++)
            {
                byte[] text = RandomAscii(random, length);
                text[position] = (byte)random.Next(0x80, 0x100);

                Assert.IsFalse(FlatHash.TryAscii(text, out _), $"length {length}, position {position}: {Convert.ToHexString(text)}");
            }
        }
    }

    /// <summary>
    /// Verifies that the test agrees with <see cref="Ascii.IsValid(ReadOnlySpan{byte})" /> on texts of every length to
    /// forty drawn from all byte values, and on every text of one and two bytes.
    /// </summary>
    [TestMethod]
    public void TryAscii_WhenTextIsAnyBytes_ShouldAgreeWithTheAsciiTest()
    {
        var random = new Random(Seed);
        var texts = new List<byte[]>();
        for (int length = 0; length <= 40; length++)
        {
            for (int sample = 0; sample < 50; sample++)
            {
                byte[] text = new byte[length];
                for (int i = 0; i < length; i++)
                    text[i] = (byte)(random.Next(4) == 0 ? random.Next(0x100) : random.Next(0x80));

                texts.Add(text);
            }
        }

        for (int first = 0; first < 0x100; first++)
        {
            texts.Add([(byte)first]);
            texts.Add([(byte)first, 0x41]);
            texts.Add([0x41, (byte)first]);
        }

        foreach (byte[] text in texts)
        {
            bool isAscii = FlatHash.TryAscii(text, out int hash);

            Assert.AreEqual(Ascii.IsValid(text), isAscii, Convert.ToHexString(text));
            if (isAscii)
                Assert.AreEqual(FlatHash.Ascii(text, ignoreCase: false), hash, Convert.ToHexString(text));
        }
    }
}
