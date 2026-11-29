// ---------------------------------------------------------------------------------------------------------------
// <copyright file="KeyStringCacheTests.Release.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

public sealed partial class KeyStringCacheTests
{
    /// <summary>
    /// Verifies that releasing the cache forgets the keys it held, so a key read again afterwards is decoded again.
    /// </summary>
    [TestMethod]
    public void Release_WhenCacheHoldsKeys_ShouldForgetThem()
    {
        var cache = new KeyStringCache();
        _ = cache.GetString("name"u8);

        cache.Release();
        long allocated = Allocated(() => _ = cache.GetString("name"u8));

        Assert.IsGreaterThan(0L, allocated, "Reading a key after the cache was released allocated nothing.");
    }

    /// <summary>
    /// Verifies that a released cache keeps keys again, so a key read twice after the release allocates nothing the
    /// second time.
    /// </summary>
    [TestMethod]
    public void Release_WhenCacheIsUsedAgain_ShouldKeepNewKeys()
    {
        var cache = new KeyStringCache();
        _ = cache.GetString("name"u8);
        cache.Release();
        Assert.AreEqual("sku", cache.GetString("sku"u8));

        long allocated = Allocated(() => _ = cache.GetString("sku"u8));

        Assert.AreEqual(0L, allocated);
    }

    /// <summary>
    /// Verifies that releasing a cache that holds nothing, or one already released, has no effect.
    /// </summary>
    [TestMethod]
    public void Release_WhenCacheIsEmpty_ShouldHaveNoEffect()
    {
        var cache = new KeyStringCache();

        cache.Release();
        cache.Release();

        Assert.AreEqual("id", cache.GetString("id"u8));
    }
}
