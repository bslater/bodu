// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8BencodeReaderTests.DictionaryKeys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Bodu.Text.Bencode.Reader;

namespace Bodu.Text.Bencode;

/// <summary>
/// Verifies the order and uniqueness rules <see cref="Utf8BencodeReader" /> applies to dictionary keys under each
/// combination of <see cref="BencodeReaderOptions.AllowUnsortedKeys" /> and
/// <see cref="BencodeReaderOptions.AllowDuplicateKeys" />, measured against a plain bytewise comparison: every ordered
/// pair of keys that differ in their first byte, in a later byte or only in length, and dictionaries of distinct and
/// repeated keys either side of the size at which the reader indexes the keys it has seen.
/// </summary>
public partial class Utf8BencodeReaderTests
{
    /// <summary>The keys whose every ordered pair the pair sweeps read, as Latin-1 text.</summary>
    private static readonly string[] s_pairKeys =
    [
        string.Empty, "a", "aa", "ab", "b", "ba", "\u0000", "\u007f", "\u0080", "\u00ff", "a\u0000", "a\u00ff", "A", "Z",
        "key", "keys", "kez", new string('x', 70), new string('x', 71), new string('x', 69) + "y",
    ];

    /// <summary>Keys of one length of which each consecutive two have the same FNV-1a hash, so that they share a bucket wherever they are indexed.</summary>
    private static readonly string[] s_collidingKeys = ["wdeefjl1", "mxyv7t3t", "7kaknw1h", "7b6apuaf", "o16ht3bv", "aabgocwa"];

    /// <summary>
    /// Verifies that two keys in ascending bytewise order are both read under every combination of the key options.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenTwoKeysAscendInByteOrder_ShouldReadBothUnderEveryOption()
    {
        foreach ((byte[] first, byte[] second) in KeyPairs())
        {
            if (CompareBytes(second, first) <= 0)
                continue;

            foreach (BencodeReaderOptions options in KeyOptions(unsorted: [false, true], duplicates: [false, true]))
                Assert.AreEqual(2, CountProperties(PairDocument(first, second), options), PairLabel(first, second, options));
        }
    }

    /// <summary>
    /// Verifies that a key equal to the key before it is rejected at its content with the duplicate-key error when
    /// duplicates are not permitted, whether or not unsorted keys are.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenTwoKeysAreEqualAndDuplicatesAreDisallowed_ShouldThrowBencodeFormatException()
    {
        foreach ((byte[] first, byte[] second) in KeyPairs())
        {
            if (CompareBytes(second, first) != 0)
                continue;

            foreach (BencodeReaderOptions options in KeyOptions(unsorted: [false, true], duplicates: [false]))
            {
                byte[] data = PairDocument(first, second);
                BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(
                    () =>
                    {
                        _ = CountProperties(data, options);
                    },
                    PairLabel(first, second, options));

                Assert.AreEqual(BencodeResourceStrings.Format_Invalid_BencodeDuplicateDictionaryKeys, ex.Message, PairLabel(first, second, options));
                Assert.AreEqual(SecondKeyOffset(first, second), ex.Offset, PairLabel(first, second, options));
            }
        }
    }

    /// <summary>
    /// Verifies that a key equal to the key before it is read when duplicates are permitted, whether or not unsorted
    /// keys are.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenTwoKeysAreEqualAndDuplicatesAreAllowed_ShouldReadBoth()
    {
        foreach ((byte[] first, byte[] second) in KeyPairs())
        {
            if (CompareBytes(second, first) != 0)
                continue;

            foreach (BencodeReaderOptions options in KeyOptions(unsorted: [false, true], duplicates: [true]))
                Assert.AreEqual(2, CountProperties(PairDocument(first, second), options), PairLabel(first, second, options));
        }
    }

    /// <summary>
    /// Verifies that a key that sorts before the key ahead of it is rejected at its content with the unordered-key
    /// error when unsorted keys are not permitted, whether or not duplicates are.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenTwoKeysDescendInByteOrderAndUnsortedKeysAreDisallowed_ShouldThrowBencodeFormatException()
    {
        foreach ((byte[] first, byte[] second) in KeyPairs())
        {
            if (CompareBytes(second, first) >= 0)
                continue;

            foreach (BencodeReaderOptions options in KeyOptions(unsorted: [false], duplicates: [false, true]))
            {
                byte[] data = PairDocument(first, second);
                BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(
                    () =>
                    {
                        _ = CountProperties(data, options);
                    },
                    PairLabel(first, second, options));

                Assert.AreEqual(BencodeResourceStrings.Format_Invalid_BencodeUnorderedDictionaryKeys, ex.Message, PairLabel(first, second, options));
                Assert.AreEqual(SecondKeyOffset(first, second), ex.Offset, PairLabel(first, second, options));
            }
        }
    }

    /// <summary>
    /// Verifies that a key that sorts before the key ahead of it is read when unsorted keys are permitted, whether or
    /// not duplicates are.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenTwoKeysDescendInByteOrderAndUnsortedKeysAreAllowed_ShouldReadBoth()
    {
        foreach ((byte[] first, byte[] second) in KeyPairs())
        {
            if (CompareBytes(second, first) >= 0)
                continue;

            foreach (BencodeReaderOptions options in KeyOptions(unsorted: [true], duplicates: [false, true]))
                Assert.AreEqual(2, CountProperties(PairDocument(first, second), options), PairLabel(first, second, options));
        }
    }

    /// <summary>
    /// Verifies that a dictionary of distinct keys in no particular order is read in full when unsorted keys are
    /// permitted but duplicates are not, at every size either side of the one at which the reader starts indexing
    /// the keys it has seen, keys that share a hash bucket included.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenAnUnsortedDictionaryHoldsDistinctKeys_ShouldReadEveryKey()
    {
        foreach (int size in (int[])[1, 2, 63, 64, 65, 66, 127, 128, 129, 1000, 4000])
        {
            List<string> keys = DistinctKeys(size, seed: size);
            byte[] data = DictionaryDocument(keys, out _);

            Assert.AreEqual(size, CountProperties(data, new BencodeReaderOptions { AllowUnsortedKeys = true }), string.Create(CultureInfo.InvariantCulture, $"{size} keys"));
        }
    }

    /// <summary>
    /// Verifies that the first repeat of a key in a dictionary in no particular order is rejected at its content with
    /// the duplicate-key error when unsorted keys are permitted but duplicates are not, whether it follows the key
    /// it repeats or stands at the end, at every size either side of the one at which the reader starts indexing the
    /// keys it has seen.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenAnUnsortedDictionaryRepeatsAKey_ShouldThrowBencodeFormatException()
    {
        foreach (int size in (int[])[2, 63, 64, 65, 66, 200, 1000])
        {
            foreach (int original in new[] { 0, 1, 2, size / 2, 62, 63, 64, size - 1 }.Where(i => i < size).Distinct())
            {
                foreach (bool adjacent in (bool[])[true, false])
                {
                    List<string> keys = DistinctKeys(size, seed: size);
                    int repeat = adjacent ? original + 1 : size;
                    keys.Insert(repeat, keys[original]);
                    byte[] data = DictionaryDocument(keys, out List<int> offsets);
                    string label = string.Create(CultureInfo.InvariantCulture, $"{size} keys, key {original} ({keys[original]}) repeated at {repeat}");

                    BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(
                        () =>
                        {
                            _ = CountProperties(data, new BencodeReaderOptions { AllowUnsortedKeys = true });
                        },
                        label);

                    Assert.AreEqual(BencodeResourceStrings.Format_Invalid_BencodeDuplicateDictionaryKeys, ex.Message, label);
                    Assert.AreEqual(offsets[repeat], ex.Offset, label);
                }
            }
        }
    }

    /// <summary>
    /// Verifies that dictionaries that open in turn at one depth, each holding keys of the one before it, are each
    /// read in full when unsorted keys are permitted but duplicates are not, whatever the sizes of the dictionaries
    /// before them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Read_WhenUnsortedDictionariesAtOneDepthShareKeys_ShouldReadEveryKey()
    {
        int[] sizes = [200, 3, 70, 70, 1, 300, 64, 65, 2];
        var document = new List<byte> { (byte)'l' };
        foreach (int size in sizes)
            document.AddRange(DictionaryDocument(DistinctKeys(size, seed: 7), out _));

        document.Add((byte)'e');

        Assert.AreEqual(sizes.Sum(), CountProperties([.. document], new BencodeReaderOptions { AllowUnsortedKeys = true }));
    }

    /// <summary>
    /// Verifies that a dictionary in no particular order that repeats one of its keys after values that are
    /// dictionaries of their own is rejected at the repeat when unsorted keys are permitted but duplicates are not,
    /// whether the outer or the inner dictionaries are large enough for the reader to index their keys.
    /// </summary>
    /// <param name="outerSize">The number of distinct keys the outer dictionary holds before the repeat.</param>
    /// <param name="innerSize">The number of keys each inner dictionary holds.</param>
    [TestMethod]
    [TestCategory("Regression")]
    [DataRow(3, 100)]
    [DataRow(100, 3)]
    [DataRow(100, 100)]
    [DataRow(65, 64)]
    public void Read_WhenAnUnsortedDictionaryRepeatsAKeyAfterInnerDictionaries_ShouldThrowBencodeFormatException(int outerSize, int innerSize)
    {
        List<string> outer = DistinctKeys(outerSize, seed: 11);
        byte[] inner = DictionaryDocument(DistinctKeys(innerSize, seed: 13), out _);
        var document = new List<byte> { (byte)'d' };
        int repeatOffset = 0;
        foreach (string key in outer.Append(outer[0]))
        {
            byte[] name = Bytes(key);
            document.AddRange(Encoding.ASCII.GetBytes(name.Length.ToString(CultureInfo.InvariantCulture) + ":"));
            repeatOffset = document.Count;
            document.AddRange(name);
            document.AddRange(inner);
        }

        document.Add((byte)'e');
        byte[] data = [.. document];

        BencodeFormatException ex = Assert.ThrowsExactly<BencodeFormatException>(() =>
        {
            _ = CountProperties(data, new BencodeReaderOptions { AllowUnsortedKeys = true });
        });

        Assert.AreEqual(BencodeResourceStrings.Format_Invalid_BencodeDuplicateDictionaryKeys, ex.Message);
        Assert.AreEqual(repeatOffset, ex.Offset);
    }

    /// <summary>
    /// Lists every ordered pair of the swept keys, a key paired with itself included.
    /// </summary>
    /// <returns>The pairs of key bytes.</returns>
    private static IEnumerable<(byte[] First, byte[] Second)> KeyPairs()
    {
        foreach (string first in s_pairKeys)
        {
            foreach (string second in s_pairKeys)
                yield return (Bytes(first), Bytes(second));
        }
    }

    /// <summary>
    /// Lists the reader options of every combination of the supplied key settings.
    /// </summary>
    /// <param name="unsorted">The values of <see cref="BencodeReaderOptions.AllowUnsortedKeys" /> to combine.</param>
    /// <param name="duplicates">The values of <see cref="BencodeReaderOptions.AllowDuplicateKeys" /> to combine.</param>
    /// <returns>The options.</returns>
    private static IEnumerable<BencodeReaderOptions> KeyOptions(bool[] unsorted, bool[] duplicates)
    {
        foreach (bool allowUnsorted in unsorted)
        {
            foreach (bool allowDuplicates in duplicates)
                yield return new BencodeReaderOptions { AllowUnsortedKeys = allowUnsorted, AllowDuplicateKeys = allowDuplicates };
        }
    }

    /// <summary>
    /// Compares two keys as Bencode orders them: byte by byte as unsigned values, then by length.
    /// </summary>
    /// <param name="left">The first key.</param>
    /// <param name="right">The second key.</param>
    /// <returns>A negative number, zero, or a positive number as <paramref name="left" /> sorts before, with, or after <paramref name="right" />.</returns>
    private static int CompareBytes(byte[] left, byte[] right)
    {
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            if (left[i] != right[i])
                return left[i] < right[i] ? -1 : 1;
        }

        return left.Length.CompareTo(right.Length);
    }

    /// <summary>
    /// Builds a dictionary of two entries whose keys are the supplied pair.
    /// </summary>
    /// <param name="first">The first key.</param>
    /// <param name="second">The second key.</param>
    /// <returns>The document's bytes.</returns>
    private static byte[] PairDocument(byte[] first, byte[] second) =>
        [(byte)'d', .. LengthPrefixed(first), .. "i1e"u8, .. LengthPrefixed(second), .. "i2ee"u8];

    /// <summary>
    /// Returns the offset of the second key's content in the document <see cref="PairDocument" /> builds.
    /// </summary>
    /// <param name="first">The first key.</param>
    /// <param name="second">The second key.</param>
    /// <returns>The byte offset.</returns>
    private static int SecondKeyOffset(byte[] first, byte[] second) =>
        1 + LengthPrefixed(first).Length + 3 + LengthPrefixed(second).Length - second.Length;

    /// <summary>
    /// Describes a key pair and the options it is read under, for an assertion message.
    /// </summary>
    /// <param name="first">The first key.</param>
    /// <param name="second">The second key.</param>
    /// <param name="options">The reader options.</param>
    /// <returns>The description.</returns>
    private static string PairLabel(byte[] first, byte[] second, BencodeReaderOptions options) =>
        string.Create(CultureInfo.InvariantCulture, $"keys [{Convert.ToHexString(first)}] then [{Convert.ToHexString(second)}], unsorted {options.AllowUnsortedKeys}, duplicates {options.AllowDuplicateKeys}");

    /// <summary>
    /// Encodes a key as a Bencode byte string: its length, a colon and its bytes.
    /// </summary>
    /// <param name="key">The key bytes.</param>
    /// <returns>The encoded byte string.</returns>
    private static byte[] LengthPrefixed(byte[] key) =>
        [.. Encoding.ASCII.GetBytes(key.Length.ToString(CultureInfo.InvariantCulture) + ":"), .. key];

    /// <summary>
    /// Lists distinct keys in a seeded order that is not sorted. A list of at least twice as many keys as there are
    /// keys that share a hash bucket includes them: the first of two pairs among the first keys read and the rest at
    /// the end, so that a dictionary large enough for the reader to index its keys looks the later ones up in the
    /// index.
    /// </summary>
    /// <param name="count">The number of keys.</param>
    /// <param name="seed">The seed of the order.</param>
    /// <returns>The keys.</returns>
    private static List<string> DistinctKeys(int count, int seed)
    {
        var random = new Random(seed);
        bool colliding = count >= 2 * s_collidingKeys.Length;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        while (keys.Count < (colliding ? count - s_collidingKeys.Length : count))
            keys.Add("k" + random.Next(1_000_000).ToString(CultureInfo.InvariantCulture));

        List<string> ordered = [.. keys.Order(StringComparer.Ordinal)];
        random.Shuffle(CollectionsMarshal.AsSpan(ordered));
        if (colliding)
        {
            ordered.Insert(0, s_collidingKeys[0]);
            ordered.Insert(1, s_collidingKeys[2]);
            ordered.AddRange([s_collidingKeys[1], s_collidingKeys[3], s_collidingKeys[4], s_collidingKeys[5]]);
        }

        return ordered;
    }

    /// <summary>
    /// Builds a dictionary of the supplied keys in their order, each with an integer value.
    /// </summary>
    /// <param name="keys">The keys, as ASCII text.</param>
    /// <param name="offsets">When the method returns, the byte offset of each key's content.</param>
    /// <returns>The document's bytes.</returns>
    private static byte[] DictionaryDocument(IReadOnlyList<string> keys, out List<int> offsets)
    {
        offsets = new List<int>(keys.Count);
        var document = new List<byte> { (byte)'d' };
        for (int i = 0; i < keys.Count; i++)
        {
            document.AddRange(Encoding.ASCII.GetBytes(keys[i].Length.ToString(CultureInfo.InvariantCulture) + ":"));
            offsets.Add(document.Count);
            document.AddRange(Encoding.ASCII.GetBytes(keys[i]));
            document.AddRange(Encoding.ASCII.GetBytes("i" + i.ToString(CultureInfo.InvariantCulture) + "e"));
        }

        document.Add((byte)'e');
        return [.. document];
    }
}
