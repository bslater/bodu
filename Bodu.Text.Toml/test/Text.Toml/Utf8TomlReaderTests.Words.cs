// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8TomlReaderTests.Words.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.Intrinsics;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="Utf8TomlReader.CountBareKeyBytes" /> and <see cref="Utf8TomlReader.CountPlainBasicStringBytes" />,
/// which test eight bytes of a bare key or a basic string at a time, <see cref="Utf8TomlReader.CountBareKeyLanes" />
/// and <see cref="Utf8TomlReader.CountPlainBasicStringLanes" />, which test sixteen, against the one-byte masks of the
/// same bytes, and the scans of whole runs that use them, <see cref="Utf8TomlReader.SkipShortBareKey" /> and
/// <see cref="Utf8TomlReader.SkipPlainBasicString" />, at every distance from the end of the source.
/// </summary>
public sealed partial class Utf8TomlReaderTests
{
    /// <summary>
    /// Verifies that every byte value, at every lane of a vector of plain bytes, ends the count at its lane exactly when
    /// the run's masks do not hold it.
    /// </summary>
    /// <param name="run">The run whose vector test is checked: <c>bare key</c> or <c>basic string</c>.</param>
    [TestMethod]
    [DataRow("bare key")]
    [DataRow("basic string")]
    public void CountPlainLanes_WhenAnyByteStandsAtAnyLane_ShouldEndTheCountWhereTheMasksDo(string run)
    {
        (ulong low, ulong high) = RunMasks(run);
        for (int value = 0; value < 256; value++)
        {
            bool plain = Utf8TomlReader.IsInByteMasks((byte)value, low, high);
            for (int lane = 0; lane < Vector128<byte>.Count; lane++)
            {
                byte[] bytes = [.. Enumerable.Repeat((byte)'x', Vector128<byte>.Count)];
                bytes[lane] = (byte)value;

                Assert.AreEqual(plain ? Vector128<byte>.Count : lane, CountLanes(run, Vector128.Create(bytes)), string.Create(CultureInfo.InvariantCulture, $"{run}: byte 0x{value:X2} in lane {lane}"));
            }
        }
    }

    /// <summary>
    /// Verifies that the count of seeded vectors of bytes drawn from around the edges of the runs' byte sets is the
    /// number of leading bytes the run's masks hold.
    /// </summary>
    /// <param name="run">The run whose vector test is checked: <c>bare key</c> or <c>basic string</c>.</param>
    [TestMethod]
    [DataRow("bare key")]
    [DataRow("basic string")]
    public void CountPlainLanes_WhenVectorsAreSeeded_ShouldCountTheLeadingBytesTheMasksHold(string run)
    {
        (ulong low, ulong high) = RunMasks(run);
        byte[] edges = [0x00, 0x08, 0x09, 0x0A, 0x1F, 0x20, 0x21, 0x22, 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x39, 0x3A, 0x40, 0x41, 0x5A, 0x5B, 0x5C, 0x5E, 0x5F, 0x60, 0x61, 0x7A, 0x7B, 0x7E, 0x7F, 0x80, 0xA0, 0xC3, 0xDF, 0xE0, 0xFF];
        var random = new Random(29);
        byte[] bytes = new byte[Vector128<byte>.Count];
        for (int sample = 0; sample < 20_000; sample++)
        {
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = random.Next(4) == 0 ? (byte)random.Next(256) : edges[random.Next(edges.Length)];

            int expected = 0;
            while (expected < bytes.Length && Utf8TomlReader.IsInByteMasks(bytes[expected], low, high))
                expected++;

            Assert.AreEqual(expected, CountLanes(run, Vector128.Create(bytes)), Convert.ToHexString(bytes));
        }
    }

    /// <summary>
    /// Verifies that a run of plain bytes stops at the end of the source, at every length of the source and every start,
    /// and at a byte that ends it, however near the end that byte stands; the bytes past the end continue the run and
    /// then end it, so a test that read them would report a longer run.
    /// </summary>
    /// <param name="run">The run whose scan is checked: <c>bare key</c> or <c>basic string</c>.</param>
    [TestMethod]
    [DataRow("bare key")]
    [DataRow("basic string")]
    public void SkipPlainRun_WhenTheSourceEndsNearTheRun_ShouldStopAtTheEndOrAtTheByteThatEndsIt(string run)
    {
        byte ending = run == "bare key" ? (byte)'=' : (byte)'"';
        byte[] buffer = new byte[96];
        for (int length = 0; length <= 64; length++)
        {
            for (int start = 0; start <= length; start++)
            {
                for (int end = start; end <= length; end++)
                {
                    for (int i = 0; i < buffer.Length; i++)
                        buffer[i] = i < length || (i - length) % 2 == 0 ? (byte)'x' : ending;

                    if (end < length)
                        buffer[end] = ending;

                    Assert.AreEqual(end, SkipRun(run, buffer.AsSpan(0, length), start), string.Create(CultureInfo.InvariantCulture, $"{run}: source of {length} bytes, run from {start}, ending at {end}"));
                }
            }
        }
    }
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

    /// <summary>
    /// Returns the masks of the bytes a run may hold.
    /// </summary>
    /// <param name="run">The run: <c>bare key</c> or <c>basic string</c>.</param>
    /// <returns>The low and high masks of the bytes the run may hold.</returns>
    private static (ulong Low, ulong High) RunMasks(string run) =>
        run == "bare key"
            ? (Utf8TomlReader.BareKeyBytesLow, Utf8TomlReader.BareKeyBytesHigh)
            : (Utf8TomlReader.PlainBasicStringBytesLow, Utf8TomlReader.PlainBasicStringBytesHigh);

    /// <summary>
    /// Applies the vector test of a run to sixteen bytes.
    /// </summary>
    /// <param name="run">The run: <c>bare key</c> or <c>basic string</c>.</param>
    /// <param name="bytes">The bytes, the first in the lowest lane.</param>
    /// <returns>The number of leading bytes the test finds the run may hold.</returns>
    private static int CountLanes(string run, Vector128<byte> bytes) =>
        run == "bare key" ? Utf8TomlReader.CountBareKeyLanes(bytes) : Utf8TomlReader.CountPlainBasicStringLanes(bytes);

    /// <summary>
    /// Applies the scan of a whole run to a source.
    /// </summary>
    /// <param name="run">The run: <c>bare key</c> or <c>basic string</c>.</param>
    /// <param name="source">The source.</param>
    /// <param name="start">The offset at which the run begins.</param>
    /// <returns>The offset of the first byte after the run, or the source's length when the run reaches its end.</returns>
    private static int SkipRun(string run, ReadOnlySpan<byte> source, int start) =>
        run == "bare key" ? Utf8TomlReader.SkipShortBareKey(source, start) : Utf8TomlReader.SkipPlainBasicString(source, start);
}
