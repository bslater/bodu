// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberBufferTests.Return.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Bencode.Serialization.Metadata;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies <see cref="MemberBuffer.Return(MemberBuffer)" />.
/// </summary>
public partial class MemberBufferTests
{
    /// <summary>
    /// Verifies that giving a buffer back clears the references it holds, so that a value it held is not kept alive by
    /// the thread's pool.
    /// </summary>
    [TestMethod]
    public void Return_WhenBufferHoldsReferences_ShouldStopKeepingThemAlive()
    {
        MemberBuffer buffer = MemberBuffer.Rent(MetadataOf<TwoMembers>());
        WeakReference held = StoreObject(buffer, 0);

        MemberBuffer.Return(buffer);
        Collect();

        Assert.IsFalse(held.IsAlive);
        Assert.IsNull(buffer.GetReference(0));
    }

    /// <summary>
    /// Verifies that giving back a buffer while a buffer of a deeper level is still lent, as after a read that failed
    /// without giving the deeper one back, gives back every deeper level too.
    /// </summary>
    [TestMethod]
    public void Return_WhenDeeperBufferIsStillLent_ShouldGiveBackEveryDeeperLevel()
    {
        TypeMetadata metadata = MetadataOf<TwoMembers>();
        int before = MemberBuffer.RentedCount;
        MemberBuffer outer = MemberBuffer.Rent(metadata);
        _ = MemberBuffer.Rent(metadata);
        _ = MemberBuffer.Rent(metadata);

        MemberBuffer.Return(outer);

        Assert.AreEqual(before, MemberBuffer.RentedCount);
        MemberBuffer again = MemberBuffer.Rent(metadata);
        MemberBuffer.Return(again);
        Assert.AreSame(outer, again);
    }

    /// <summary>
    /// Verifies that giving back a buffer that was created for one read, because its type is too large to keep, leaves
    /// the thread's pool as it was.
    /// </summary>
    [TestMethod]
    public void Return_WhenBufferWasNotLentFromThePool_ShouldLeaveThePoolAsItWas()
    {
        TypeMetadata small = MetadataOf<TwoMembers>();
        int before = MemberBuffer.RentedCount;
        MemberBuffer outer = MemberBuffer.Rent(small);
        MemberBuffer unpooled = MemberBuffer.Rent(WideMetadataOf(MemberBuffer.MaxRetainedSlotCount + 1));

        MemberBuffer.Return(unpooled);

        Assert.AreEqual(before + 1, MemberBuffer.RentedCount);
        MemberBuffer.Return(outer);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
    }
}
