// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ElementListCacheTests.Rent.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies <see cref="ElementListCache{T}.Rent" />.
/// </summary>
public partial class ElementListCacheTests
{
    /// <summary>
    /// Verifies that the list taken is empty and that a list given back is the one taken next.
    /// </summary>
    [TestMethod]
    public void Rent_WhenListWasGivenBack_ShouldTakeThatListEmpty()
    {
        List<int> first = ElementListCache<int>.Rent();
        first.Add(1);
        first.Add(2);
        ElementListCache<int>.Return(first);

        List<int> second = ElementListCache<int>.Rent();

        Assert.AreSame(first, second);
        Assert.IsEmpty(second);
    }

    /// <summary>
    /// Verifies that a list taken while the thread's list is in use, as for a nested collection of the same element
    /// type, is another list.
    /// </summary>
    [TestMethod]
    public void Rent_WhenTheThreadsListIsInUse_ShouldTakeAnotherList()
    {
        List<int> outer = ElementListCache<int>.Rent();
        List<int> inner = ElementListCache<int>.Rent();

        Assert.AreNotSame(outer, inner);
        ElementListCache<int>.Return(inner);
        ElementListCache<int>.Return(outer);
    }

    /// <summary>
    /// Verifies that the list of another thread is not taken.
    /// </summary>
    [TestMethod]
    public void Rent_WhenAnotherThreadGaveBackItsList_ShouldNotTakeThatList()
    {
        List<int>? other = null;
        var thread = new Thread(() =>
        {
            other = ElementListCache<int>.Rent();
            ElementListCache<int>.Return(other);
        });
        thread.Start();
        thread.Join();

        List<int> mine = ElementListCache<int>.Rent();
        ElementListCache<int>.Return(mine);

        Assert.IsNotNull(other);
        Assert.AreNotSame(other, mine);
    }
}
