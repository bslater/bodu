// ---------------------------------------------------------------------------------------------------------------
// <copyright file="KeyStringCacheTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the behavior of <see cref="KeyStringCache" />, through which a parse decodes its keys: each read returns the
/// text <see cref="Encoding.UTF8" /> decodes, a key read again allocates nothing, and the cache stays within its bounds.
/// </summary>
/// <remarks>
/// Whether a read shares an earlier string is measured by the bytes it allocates on the current thread, which is zero
/// for a key the cache holds and at least the decoded string for one it does not.
/// </remarks>
[TestClass]
public sealed partial class KeyStringCacheTests
{
    /// <summary>
    /// Computes the hash by which a <see cref="KeyStringCache" /> finds a key, as its private <c>Hash</c> method does.
    /// </summary>
    /// <param name="utf8">The UTF-8 text of the key, of one byte or more.</param>
    /// <returns>The hash of the bytes, under the seed the cache chose for this process.</returns>
    private delegate int KeyHash(ReadOnlySpan<byte> utf8);

    /// <summary>
    /// Measures the bytes the current thread allocates while running an action.
    /// </summary>
    /// <param name="action">The action to measure.</param>
    /// <returns>The bytes allocated on the current thread by the action.</returns>
    private static long Allocated(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// Creates distinct ASCII keys of one length, each ending in its zero-padded index.
    /// </summary>
    /// <param name="count">The number of keys.</param>
    /// <param name="length">The length of each key in bytes, at least six.</param>
    /// <param name="first">The index of the first key, so that runs that do not overlap make keys that differ.</param>
    /// <returns>The UTF-8 bytes of the keys.</returns>
    private static byte[][] DistinctKeys(int count, int length, int first = 0)
    {
        var keys = new byte[count][];
        for (int i = 0; i < count; i++)
        {
            string index = (first + i).ToString("D6", CultureInfo.InvariantCulture);
            keys[i] = Encoding.UTF8.GetBytes(new string('k', length - index.Length) + index);
        }

        return keys;
    }

    /// <summary>
    /// Reads every key once, or every key twice in a row so that the cache finds each of them again.
    /// </summary>
    /// <param name="cache">The cache to read through.</param>
    /// <param name="keys">The UTF-8 bytes of the keys.</param>
    /// <param name="twice"><see langword="true" /> to read each key a second time straight after the first.</param>
    private static void ReadAll(KeyStringCache cache, byte[][] keys, bool twice = false)
    {
        foreach (byte[] key in keys)
        {
            _ = cache.GetString(key);
            if (twice)
                _ = cache.GetString(key);
        }
    }

    /// <summary>
    /// Measures the bytes the second of two reads of a key allocates, which is nothing when the cache kept the key at
    /// the first read and a string of its own when it did not.
    /// </summary>
    /// <param name="cache">The cache to read through.</param>
    /// <param name="key">The UTF-8 bytes of a key the cache has not read.</param>
    /// <returns>The bytes the second read allocates on the current thread.</returns>
    private static long AllocatedByReadingAgain(KeyStringCache cache, byte[] key)
    {
        _ = cache.GetString(key);
        return Allocated(() => _ = cache.GetString(key));
    }
}
