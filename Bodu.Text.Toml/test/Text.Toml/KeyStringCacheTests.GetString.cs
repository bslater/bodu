// ---------------------------------------------------------------------------------------------------------------
// <copyright file="KeyStringCacheTests.GetString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

public sealed partial class KeyStringCacheTests
{
    /// <summary>
    /// Verifies that empty key text decodes to <see cref="string.Empty" />, as <see cref="Encoding.UTF8" /> decodes it.
    /// </summary>
    [TestMethod]
    public void GetString_WhenTextIsEmpty_ShouldReturnEmptyString()
    {
        var cache = new KeyStringCache();

        Assert.AreSame(string.Empty, cache.GetString([]));
    }

    /// <summary>
    /// Verifies that a key decodes to its text when it is first read and again when it is read from the cache.
    /// </summary>
    /// <param name="text">The text of the key.</param>
    [TestMethod]
    [DataRow("a")]
    [DataRow("name")]
    [DataRow("quoted key")]
    [DataRow("tab\tkey")]
    [DataRow("été")]
    [DataRow("€")]
    [DataRow("𝄞 clef")]
    public void GetString_WhenKeyIsUtf8_ShouldReturnItsText(string text)
    {
        var cache = new KeyStringCache();

        string first = cache.GetString(Encoding.UTF8.GetBytes(text));
        string again = cache.GetString(Encoding.UTF8.GetBytes(text));

        Assert.AreEqual(text, first);
        Assert.AreEqual(text, again);
    }

    /// <summary>
    /// Verifies that bytes that are not valid UTF-8 decode as <see cref="Encoding.UTF8" /> decodes them, each invalid
    /// sequence replaced, when first read and again when read from the cache, though several decode to the same text.
    /// </summary>
    [TestMethod]
    public void GetString_WhenBytesAreNotValidUtf8_ShouldDecodeAsEncodingUtf8Does()
    {
        byte[][] keys = [[0x80], [0xFF], [0xC0, 0x80], [0xED, 0xA0, 0x80], [0x61, 0xFF, 0x62], [0xE2, 0x82], [0xF0, 0x9F, 0x98]];
        var cache = new KeyStringCache();

        foreach (byte[] key in keys)
        {
            string expected = Encoding.UTF8.GetString(key);
            Assert.AreEqual(expected, cache.GetString(key));
            Assert.AreEqual(expected, cache.GetString([.. key]));
        }
    }

    /// <summary>
    /// Verifies that reading a key the cache holds again, from a different buffer of the same bytes, allocates nothing,
    /// so every read shares the string the first one decoded.
    /// </summary>
    [TestMethod]
    public void GetString_WhenKeyIsReadAgain_ShouldNotAllocate()
    {
        var cache = new KeyStringCache();
        _ = cache.GetString("quantity"u8);
        byte[] again = "quantity"u8.ToArray();

        long allocated = Allocated(() =>
        {
            for (int i = 0; i < 1_000; i++)
                _ = cache.GetString(again);
        });

        Assert.AreEqual(0L, allocated, $"Reading a held key 1,000 times allocated {allocated} bytes.");
    }

    /// <summary>
    /// Verifies that a key of <see cref="KeyStringCache.MaxKeyLength" /> bytes, the longest the cache keeps, allocates
    /// nothing when it is read again.
    /// </summary>
    [TestMethod]
    public void GetString_WhenKeyIsAsLongAsTheCacheKeeps_ShouldNotAllocateWhenReadAgain()
    {
        var cache = new KeyStringCache();
        byte[] key = DistinctKeys(1, KeyStringCache.MaxKeyLength)[0];
        _ = cache.GetString(key);

        long allocated = Allocated(() => _ = cache.GetString(key));

        Assert.AreEqual(0L, allocated);
    }

    /// <summary>
    /// Verifies that a key longer than <see cref="KeyStringCache.MaxKeyLength" /> bytes is not kept, so each read decodes
    /// a string of its own.
    /// </summary>
    [TestMethod]
    public void GetString_WhenKeyIsLongerThanTheCacheKeeps_ShouldAllocateEveryRead()
    {
        var cache = new KeyStringCache();
        byte[] key = DistinctKeys(1, KeyStringCache.MaxKeyLength + 1)[0];
        _ = cache.GetString(key);

        long allocated = Allocated(() => _ = cache.GetString(key));

        Assert.IsGreaterThan(2L * key.Length, allocated, $"Reading a {key.Length}-byte key again allocated only {allocated} bytes.");
    }

    /// <summary>
    /// Verifies that keys read while the table grows are all kept, so reading every one of them again allocates nothing.
    /// </summary>
    [TestMethod]
    public void GetString_WhenTableGrows_ShouldKeepEveryKey()
    {
        var cache = new KeyStringCache();
        byte[][] keys = DistinctKeys(200, length: 9);
        foreach (byte[] key in keys)
            _ = cache.GetString(key);

        long allocated = Allocated(() =>
        {
            foreach (byte[] key in keys)
                _ = cache.GetString(key);
        });

        Assert.AreEqual(0L, allocated, $"Reading 200 held keys again allocated {allocated} bytes.");
    }

    /// <summary>
    /// Verifies that more distinct keys than the cache holds each decode to their own text, when first read and when
    /// read again, while the table grows and the cache starts over.
    /// </summary>
    [TestMethod]
    public void GetString_WhenKeysOutnumberTheCache_ShouldReturnEachKeysText()
    {
        var cache = new KeyStringCache();
        byte[][] keys = DistinctKeys((2 * KeyStringCache.MaxEntries) + 3, length: 10);

        for (int pass = 0; pass < 2; pass++)
        {
            foreach (byte[] key in keys)
                Assert.AreEqual(Encoding.UTF8.GetString(key), cache.GetString(key));
        }
    }

    /// <summary>
    /// Verifies that once the cache has held <see cref="KeyStringCache.MaxEntries" /> keys, each found again, it starts
    /// over, so the first key read is decoded again while the key read last is still held.
    /// </summary>
    [TestMethod]
    public void GetString_WhenKeysFillTheCache_ShouldStartOverKeepingTheKeysReadLast()
    {
        var cache = new KeyStringCache();
        byte[][] keys = DistinctKeys((2 * KeyStringCache.MaxEntries) + 1, length: 10);
        ReadAll(cache, keys, twice: true);

        long last = Allocated(() => _ = cache.GetString(keys[^1]));
        long first = Allocated(() => _ = cache.GetString(keys[0]));

        Assert.AreEqual(0L, last, $"Reading the key read last allocated {last} bytes.");
        Assert.IsGreaterThan(0L, first, "Reading the first key allocated nothing, so the cache kept it past its bound.");
    }

    /// <summary>
    /// Verifies that a key whose bytes would take the cache past <see cref="KeyStringCache.MaxByteCount" /> bytes starts
    /// it over, so the first key read is decoded again while the key read last is held.
    /// </summary>
    [TestMethod]
    public void GetString_WhenKeysFillTheKeyStore_ShouldStartOverKeepingTheKeysReadLast()
    {
        var cache = new KeyStringCache();
        byte[][] keys = DistinctKeys((KeyStringCache.MaxByteCount / KeyStringCache.MaxKeyLength) + 1, KeyStringCache.MaxKeyLength);
        ReadAll(cache, keys, twice: true);

        long last = Allocated(() => _ = cache.GetString(keys[^1]));
        long first = Allocated(() => _ = cache.GetString(keys[0]));

        Assert.AreEqual(0L, last, $"Reading the key read last allocated {last} bytes.");
        Assert.IsGreaterThan(0L, first, "Reading the first key allocated nothing, so the cache kept it past its bound.");
    }

    /// <summary>
    /// Verifies that a cache that fills up with keys it never found again decodes the keys that follow without keeping
    /// them, so a key read twice straight afterwards allocates at both reads.
    /// </summary>
    [TestMethod]
    public void GetString_WhenCacheFillsWithKeysThatDoNotRepeat_ShouldDecodeTheNextKeysWithoutKeepingThem()
    {
        var cache = new KeyStringCache();
        ReadAll(cache, DistinctKeys(KeyStringCache.MaxEntries + 1, length: 10));

        long allocated = AllocatedByReadingAgain(cache, DistinctKeys(1, length: 10, first: 900_000)[0]);

        Assert.IsGreaterThan(0L, allocated, "A key read again straight after the cache filled with keys that did not repeat allocated nothing.");
    }

    /// <summary>
    /// Verifies that the cache keeps keys again once it has decoded <see cref="KeyStringCache.InitialBypassLength" />
    /// keys without them, after it filled up with keys it never found again.
    /// </summary>
    [TestMethod]
    public void GetString_WhenTheKeysDecodedWithoutTheCacheRunOut_ShouldKeepKeysAgain()
    {
        var cache = new KeyStringCache();
        ReadAll(cache, DistinctKeys(KeyStringCache.MaxEntries + 1, length: 10));
        ReadAll(cache, DistinctKeys(KeyStringCache.InitialBypassLength, length: 10, first: 100_000));

        long allocated = AllocatedByReadingAgain(cache, DistinctKeys(1, length: 10, first: 900_000)[0]);

        Assert.AreEqual(0L, allocated, $"A key read again after the cache's bypass ran out allocated {allocated} bytes.");
    }

    /// <summary>
    /// Verifies that a cache that fills up a second time in a row with keys it never found again decodes twice as many
    /// keys without them, so a key read twice after the first span's length is still decoded at both reads.
    /// </summary>
    [TestMethod]
    public void GetString_WhenCacheFillsWithKeysThatDoNotRepeatAgain_ShouldDecodeTwiceAsManyKeysWithoutKeepingThem()
    {
        // The key that empties the cache is kept, so after the first fill the cache fills again with one key fewer.
        var cache = new KeyStringCache();
        ReadAll(cache, DistinctKeys(KeyStringCache.MaxEntries + 1, length: 10));
        ReadAll(cache, DistinctKeys(KeyStringCache.InitialBypassLength, length: 10, first: 100_000));
        ReadAll(cache, DistinctKeys(KeyStringCache.MaxEntries, length: 10, first: 200_000));
        ReadAll(cache, DistinctKeys(KeyStringCache.InitialBypassLength, length: 10, first: 300_000));

        long allocated = AllocatedByReadingAgain(cache, DistinctKeys(1, length: 10, first: 900_000)[0]);

        Assert.IsGreaterThan(0L, allocated, "The second bypass in a row was no longer than the first.");
    }

    /// <summary>
    /// Verifies that a cache that fills up with keys it found again, after filling up with keys it did not, goes back
    /// to the shortest bypass, so the next fill with keys that do not repeat decodes only
    /// <see cref="KeyStringCache.InitialBypassLength" /> keys without the cache.
    /// </summary>
    [TestMethod]
    public void GetString_WhenCacheFillsWithKeysThatRepeat_ShouldShortenTheNextBypass()
    {
        var cache = new KeyStringCache();
        ReadAll(cache, DistinctKeys(KeyStringCache.MaxEntries + 1, length: 10));
        ReadAll(cache, DistinctKeys(KeyStringCache.InitialBypassLength, length: 10, first: 100_000));
        ReadAll(cache, DistinctKeys(KeyStringCache.MaxEntries + 1, length: 10, first: 200_000), twice: true);
        ReadAll(cache, DistinctKeys(KeyStringCache.MaxEntries + 1, length: 10, first: 300_000));
        ReadAll(cache, DistinctKeys(KeyStringCache.InitialBypassLength, length: 10, first: 400_000));

        long allocated = AllocatedByReadingAgain(cache, DistinctKeys(1, length: 10, first: 900_000)[0]);

        Assert.AreEqual(0L, allocated, $"After the cache filled with repeated keys, the next bypass was longer than the shortest; a key read again allocated {allocated} bytes.");
    }

    /// <summary>
    /// Verifies that the bypass never exceeds <see cref="KeyStringCache.MaxBypassLength" /> keys, however often in a row
    /// the cache fills up with keys it never found again.
    /// </summary>
    [TestMethod]
    public void GetString_WhenCacheFillsWithKeysThatDoNotRepeatMany_ShouldDecodeAtMostTheLongestBypassWithoutIt()
    {
        // Each fill but the first needs one key fewer, since the key that emptied the cache before was kept, and each
        // bypass is read to its end, twice as long as the one before until the longest.
        var cache = new KeyStringCache();
        int first = 0;
        int bypass = KeyStringCache.InitialBypassLength;
        for (int fill = 0; bypass <= KeyStringCache.MaxBypassLength && fill < 8; fill++)
        {
            int keys = fill == 0 ? KeyStringCache.MaxEntries + 1 : KeyStringCache.MaxEntries;
            ReadAll(cache, DistinctKeys(keys, length: 10, first));
            ReadAll(cache, DistinctKeys(bypass, length: 10, first + keys));
            first += keys + bypass;
            bypass = Math.Min(2 * bypass, KeyStringCache.MaxBypassLength);
        }

        long allocated = AllocatedByReadingAgain(cache, DistinctKeys(1, length: 10, first)[0]);

        Assert.AreEqual(0L, allocated, $"A bypass ran past {KeyStringCache.MaxBypassLength} keys; a key read again after it allocated {allocated} bytes.");
    }

    /// <summary>
    /// Verifies that a key for which no slot is free within <see cref="KeyStringCache.MaxProbes" /> slots of the one it
    /// hashes to, once the table has grown, is decoded without being kept, while the keys that fill those slots stay
    /// kept.
    /// </summary>
    /// <remarks>
    /// The hash is seeded at random once per process, so the keys are found by hashing candidates through the cache's
    /// own hash: <see cref="KeyStringCache.MaxProbes" /> + 1 keys that all hash to the first slot of a 256-slot table,
    /// the table the cache grows to when it holds <see cref="KeyStringCache.MaxProbes" /> keys.
    /// </remarks>
    [TestMethod]
    public void GetString_WhenNoSlotIsFreeWithinTheProbeLimit_ShouldDecodeTheKeyWithoutKeepingIt()
    {
        KeyHash hash = typeof(KeyStringCache)
            .GetMethod("Hash", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<KeyHash>();
        var colliding = new List<byte[]>(KeyStringCache.MaxProbes + 1);
        for (int first = 0; colliding.Count <= KeyStringCache.MaxProbes && first < 10_000_000; first += 1_000)
        {
            foreach (byte[] candidate in DistinctKeys(1_000, length: 10, first))
            {
                if ((hash(candidate) & 255) == 0 && colliding.Count <= KeyStringCache.MaxProbes)
                    colliding.Add(candidate);
            }
        }

        Assert.HasCount(KeyStringCache.MaxProbes + 1, colliding);
        byte[] overflowing = colliding[^1];
        var cache = new KeyStringCache();
        foreach (byte[] key in colliding)
            Assert.AreEqual(Encoding.UTF8.GetString(key), cache.GetString(key));

        long allocatedByOverflowing = Allocated(() => _ = cache.GetString(overflowing));
        byte[][] kept = colliding.GetRange(0, KeyStringCache.MaxProbes).ToArray();
        long allocatedByKept = Allocated(() =>
        {
            foreach (byte[] key in kept)
                _ = cache.GetString(key);
        });

        Assert.IsGreaterThan(0L, allocatedByOverflowing, "The key past the probe limit was kept.");
        Assert.AreEqual(0L, allocatedByKept, $"Reading the {KeyStringCache.MaxProbes} kept keys again allocated {allocatedByKept} bytes.");
    }

    /// <summary>
    /// Verifies that a long run of reads of seeded keys of every length the cache keeps and beyond, in ASCII, in
    /// multi-byte UTF-8 and in invalid UTF-8, each repeated at random, returns the text <see cref="Encoding.UTF8" />
    /// decodes from the bytes every time.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void GetString_WhenReadingSeededKeys_ShouldMatchEncodingUtf8()
    {
        var random = new Random(20261129);
        byte[] alphabet = Encoding.UTF8.GetBytes("abcXYZ019_-. é€𝄞");
        var pool = new byte[3_000][];
        for (int i = 0; i < pool.Length; i++)
        {
            var key = new byte[random.Next(0, KeyStringCache.MaxKeyLength + 40)];
            for (int j = 0; j < key.Length; j++)
                key[j] = random.Next(16) == 0 ? (byte)random.Next(0x80, 0x100) : alphabet[random.Next(alphabet.Length)];

            pool[i] = key;
        }

        var cache = new KeyStringCache();
        for (int read = 0; read < 60_000; read++)
        {
            byte[] key = pool[random.Next(read < 10_000 ? 300 : pool.Length)];
            Assert.AreEqual(Encoding.UTF8.GetString(key), cache.GetString(key));
        }
    }
}
