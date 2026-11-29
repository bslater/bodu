// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlKeyIndexTests.Release.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

public sealed partial class TomlKeyIndexTests
{
    /// <summary>
    /// Verifies that releasing an index empties it, so it finds nothing it held, and that it can be used again, starting
    /// empty, in slots it rents afresh.
    /// </summary>
    [TestMethod]
    public void Release_WhenIndexHoldsChildren_ShouldEmptyItForReuse()
    {
        KeyStore store = Store(DistinctKeys(200));
        TomlKeyIndex index = default;
        AddAll(ref index, store, _ => 0);

        index.Release();

        Assert.AreEqual(-1, Find(index, store, 0, store.Keys[1]));
        KeyStore next = Store("next");
        AddAll(ref index, next, _ => 0);
        Assert.AreEqual(1, Find(index, next, 0, "next"));
        Assert.AreEqual(-1, Find(index, next, 0, store.Keys[1]));
        index.Release();
    }

    /// <summary>
    /// Verifies that releasing an index that holds nothing, or releasing one twice, has no effect.
    /// </summary>
    [TestMethod]
    public void Release_WhenIndexHoldsNothing_ShouldHaveNoEffect()
    {
        KeyStore store = Store("a");
        TomlKeyIndex index = default;

        index.Release();
        AddAll(ref index, store, _ => 0);
        index.Release();
        index.Release();

        Assert.AreEqual(-1, Find(index, store, 0, "a"));
    }
}
