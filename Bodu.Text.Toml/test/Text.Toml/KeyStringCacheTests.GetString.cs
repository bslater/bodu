// ---------------------------------------------------------------------------------------------------------------
// <copyright file="KeyStringCacheTests.GetString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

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
    /// Verifies that once the cache has held <see cref="KeyStringCache.MaxEntries" /> keys it starts over, so the first
    /// key read is decoded again while the key read last is still held.
    /// </summary>
    [TestMethod]
    public void GetString_WhenKeysFillTheCache_ShouldStartOverKeepingTheKeysReadLast()
    {
        var cache = new KeyStringCache();
        byte[][] keys = DistinctKeys((2 * KeyStringCache.MaxEntries) + 1, length: 10);
        foreach (byte[] key in keys)
            _ = cache.GetString(key);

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
        foreach (byte[] key in keys)
            _ = cache.GetString(key);

        long last = Allocated(() => _ = cache.GetString(keys[^1]));
        long first = Allocated(() => _ = cache.GetString(keys[0]));

        Assert.AreEqual(0L, last, $"Reading the key read last allocated {last} bytes.");
        Assert.IsGreaterThan(0L, first, "Reading the first key allocated nothing, so the cache kept it past its bound.");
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
