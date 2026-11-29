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
    /// <returns>The UTF-8 bytes of the keys.</returns>
    private static byte[][] DistinctKeys(int count, int length)
    {
        var keys = new byte[count][];
        for (int i = 0; i < count; i++)
        {
            string index = i.ToString("D6", CultureInfo.InvariantCulture);
            keys[i] = Encoding.UTF8.GetBytes(new string('k', length - index.Length) + index);
        }

        return keys;
    }
}
