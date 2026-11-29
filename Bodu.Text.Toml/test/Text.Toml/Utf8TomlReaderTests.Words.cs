// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.Words.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Globalization;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="Utf8TomlReader.CountBareKeyBytes" /> and <see cref="Utf8TomlReader.CountPlainBasicStringBytes" />,
/// which test eight bytes of a bare key or a basic string at a time, against the one-byte masks of the same bytes.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that every byte value, at every lane of a word of plain bytes, ends the count at its lane exactly when
    /// the run's masks do not hold it.
    /// </summary>
    /// <param name="run">The run whose word test is checked: <c>bare key</c> or <c>basic string</c>.</param>
    [TestMethod]
    [DataRow("bare key")]
    [DataRow("basic string")]
    public void CountPlainBytes_WhenAnyByteStandsAtAnyLane_ShouldEndTheCountWhereTheMasksDo(string run)
    {
        (Func<ulong, int> count, ulong low, ulong high) = WordTest(run);
        for (int value = 0; value < 256; value++)
        {
            bool plain = Utf8TomlReader.IsInByteMasks((byte)value, low, high);
            for (int lane = 0; lane < sizeof(ulong); lane++)
            {
                byte[] bytes = [.. Enumerable.Repeat((byte)'x', sizeof(ulong))];
                bytes[lane] = (byte)value;

                Assert.AreEqual(plain ? sizeof(ulong) : lane, count(BinaryPrimitives.ReadUInt64LittleEndian(bytes)), string.Create(CultureInfo.InvariantCulture, $"{run}: byte 0x{value:X2} in lane {lane}"));
            }
        }
    }

    /// <summary>
    /// Verifies that the count of seeded words of bytes drawn from around the edges of the runs' byte sets is the
    /// number of leading bytes the run's masks hold.
    /// </summary>
    /// <param name="run">The run whose word test is checked: <c>bare key</c> or <c>basic string</c>.</param>
    [TestMethod]
    [DataRow("bare key")]
    [DataRow("basic string")]
    public void CountPlainBytes_WhenWordsAreSeeded_ShouldCountTheLeadingBytesTheMasksHold(string run)
    {
        (Func<ulong, int> count, ulong low, ulong high) = WordTest(run);
        byte[] edges = [0x00, 0x08, 0x09, 0x0A, 0x1F, 0x20, 0x21, 0x22, 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x39, 0x3A, 0x40, 0x41, 0x5A, 0x5B, 0x5C, 0x5E, 0x5F, 0x60, 0x61, 0x7A, 0x7B, 0x7E, 0x7F, 0x80, 0xA0, 0xC3, 0xDF, 0xE0, 0xFF];
        var random = new Random(17);
        byte[] bytes = new byte[sizeof(ulong)];
        for (int sample = 0; sample < 20_000; sample++)
        {
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = random.Next(4) == 0 ? (byte)random.Next(256) : edges[random.Next(edges.Length)];

            int expected = 0;
            while (expected < bytes.Length && Utf8TomlReader.IsInByteMasks(bytes[expected], low, high))
                expected++;

            Assert.AreEqual(expected, count(BinaryPrimitives.ReadUInt64LittleEndian(bytes)), Convert.ToHexString(bytes));
        }
    }

    /// <summary>
    /// Returns the word test of a run and the masks of its bytes.
    /// </summary>
    /// <param name="run">The run: <c>bare key</c> or <c>basic string</c>.</param>
    /// <returns>The word test, and the low and high masks of the bytes the run may hold.</returns>
    private static (Func<ulong, int> Count, ulong Low, ulong High) WordTest(string run) =>
        run == "bare key"
            ? (Utf8TomlReader.CountBareKeyBytes, Utf8TomlReader.BareKeyBytesLow, Utf8TomlReader.BareKeyBytesHigh)
            : (Utf8TomlReader.CountPlainBasicStringBytes, Utf8TomlReader.PlainBasicStringBytesLow, Utf8TomlReader.PlainBasicStringBytesHigh);
}
