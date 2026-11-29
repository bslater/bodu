// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlKeyIndexTests.Add.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

public sealed partial class TomlKeyIndexTests
{
    /// <summary>
    /// Verifies that an index holding either side of the counts at which it grows - its first 64 slots half full, and
    /// many times that - finds every child it holds, across the tables it covers.
    /// </summary>
    /// <param name="count">The number of children added.</param>
    [TestMethod]
    [DataRow(31)]
    [DataRow(32)]
    [DataRow(33)]
    [DataRow(1_000)]
    public void Add_WhenIndexGrows_ShouldFindEveryChild(int count)
    {
        KeyStore store = Store(DistinctKeys(count));
        TomlKeyIndex index = default;
        AddAll(ref index, store, row => row % 3);

        for (int row = 1; row <= count; row++)
        {
            Assert.AreEqual(row, Find(index, store, row % 3, store.Keys[row]), $"The child at row {row}.");
            Assert.AreEqual(-1, Find(index, store, (row + 1) % 3, store.Keys[row]), $"The child at row {row}, in another table.");
        }

        index.Release();
    }

    /// <summary>
    /// Verifies that two indexes in use at once, as two documents hold them, each find only their own children, so that
    /// renting one's slots from the shared pool leaves the other's alone.
    /// </summary>
    [TestMethod]
    public void Add_WhenTwoIndexesAreInUse_ShouldKeepTheirEntriesApart()
    {
        KeyStore first = Store(DistinctKeys(100));
        KeyStore second = Store("other", "keys");
        TomlKeyIndex firstIndex = default;
        TomlKeyIndex secondIndex = default;

        AddAll(ref firstIndex, first, _ => 0);
        AddAll(ref secondIndex, second, _ => 0);

        Assert.AreEqual(50, Find(firstIndex, first, 0, first.Keys[50]));
        Assert.AreEqual(-1, Find(firstIndex, first, 0, "other"));
        Assert.AreEqual(1, Find(secondIndex, second, 0, "other"));
        Assert.AreEqual(-1, Find(secondIndex, second, 0, first.Keys[50]));
        firstIndex.Release();
        secondIndex.Release();
    }
}
