// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ElementListCacheTests.Return.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies <see cref="ElementListCache{T}.Return(List{T})" />.
/// </summary>
public partial class ElementListCacheTests
{
    /// <summary>
    /// Verifies that a list given back no longer keeps its elements alive.
    /// </summary>
    [TestMethod]
    public void Return_WhenListHoldsReferences_ShouldStopKeepingThemAlive()
    {
        List<object> list = ElementListCache<object>.Rent();
        WeakReference held = AddObject(list);

        ElementListCache<object>.Return(list);
        Collect();

        Assert.IsFalse(held.IsAlive);
        Assert.IsEmpty(list);
    }

    /// <summary>
    /// Verifies that a list whose capacity is exactly <see cref="ElementListCache{T}.MaxRetainedCapacity" /> is kept.
    /// </summary>
    [TestMethod]
    public void Return_WhenCapacityIsMaxRetainedCapacity_ShouldKeepTheList()
    {
        var list = new List<int>(ElementListCache<int>.MaxRetainedCapacity);

        ElementListCache<int>.Return(list);

        Assert.AreSame(list, ElementListCache<int>.Rent());
    }

    /// <summary>
    /// Verifies that a list whose capacity grew beyond <see cref="ElementListCache{T}.MaxRetainedCapacity" /> is not
    /// kept.
    /// </summary>
    [TestMethod]
    public void Return_WhenCapacityIsBeyondMaxRetainedCapacity_ShouldNotKeepTheList()
    {
        var list = new List<int>(ElementListCache<int>.MaxRetainedCapacity + 1);

        ElementListCache<int>.Return(list);
        List<int> next = ElementListCache<int>.Rent();
        ElementListCache<int>.Return(next);

        Assert.AreNotSame(list, next);
    }
}
