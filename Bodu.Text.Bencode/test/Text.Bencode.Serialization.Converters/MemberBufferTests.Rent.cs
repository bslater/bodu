// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberBufferTests.Rent.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Bencode.Serialization.Metadata;

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies <see cref="MemberBuffer.Rent(TypeMetadata)" />.
/// </summary>
public partial class MemberBufferTests
{
    /// <summary>
    /// Verifies that a lent buffer records no member of the type as read and takes one level of the thread's pool.
    /// </summary>
    [TestMethod]
    public void Rent_WhenTypeIsSmall_ShouldLendBufferWithNoMemberRead()
    {
        TypeMetadata metadata = MetadataOf<TwoMembers>();
        int before = MemberBuffer.RentedCount;

        MemberBuffer buffer = MemberBuffer.Rent(metadata);
        try
        {
            Assert.AreEqual(before + 1, MemberBuffer.RentedCount);
            Assert.IsFalse(buffer.IsPresent(0));
            Assert.IsFalse(buffer.IsPresent(1));
        }
        finally
        {
            MemberBuffer.Return(buffer);
        }

        Assert.AreEqual(before, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Verifies that a buffer lent while another is in use, as for a nested object, is a different buffer at the next
    /// level, and that both are given back.
    /// </summary>
    [TestMethod]
    public void Rent_WhenAnotherBufferIsInUse_ShouldLendADifferentBuffer()
    {
        TypeMetadata metadata = MetadataOf<TwoMembers>();
        int before = MemberBuffer.RentedCount;

        MemberBuffer outer = MemberBuffer.Rent(metadata);
        MemberBuffer inner = MemberBuffer.Rent(metadata);

        Assert.AreNotSame(outer, inner);
        Assert.AreEqual(before + 2, MemberBuffer.RentedCount);

        MemberBuffer.Return(inner);
        MemberBuffer.Return(outer);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Verifies that a buffer given back is lent again for the next object, without the members the earlier object
    /// read.
    /// </summary>
    [TestMethod]
    public void Rent_WhenBufferWasGivenBack_ShouldReuseItWithNoMemberRead()
    {
        TypeMetadata metadata = MetadataOf<TwoMembers>();
        MemberBuffer first = MemberBuffer.Rent(metadata);
        first.SetPresent(0);
        first.SetPresent(1);
        MemberBuffer.Return(first);

        MemberBuffer second = MemberBuffer.Rent(metadata);
        try
        {
            Assert.AreSame(first, second);
            Assert.IsFalse(second.IsPresent(0));
            Assert.IsFalse(second.IsPresent(1));
        }
        finally
        {
            MemberBuffer.Return(second);
        }
    }

    /// <summary>
    /// Verifies that a buffer is lent for a type with exactly <see cref="MemberBuffer.MaxRetainedSlotCount" />
    /// members, and kept for the next read.
    /// </summary>
    [TestMethod]
    public void Rent_WhenTypeHasMaxRetainedSlotCountMembers_ShouldLendAPooledBuffer()
    {
        TypeMetadata metadata = WideMetadataOf(MemberBuffer.MaxRetainedSlotCount);
        int before = MemberBuffer.RentedCount;
        Assert.AreEqual(MemberBuffer.MaxRetainedSlotCount, metadata.PropertyCount);

        MemberBuffer first = MemberBuffer.Rent(metadata);
        Assert.AreEqual(before + 1, MemberBuffer.RentedCount);
        MemberBuffer.Return(first);
        MemberBuffer second = MemberBuffer.Rent(metadata);
        MemberBuffer.Return(second);

        Assert.AreSame(first, second);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Verifies that a buffer for a type with one member more than <see cref="MemberBuffer.MaxRetainedSlotCount" /> is
    /// created for its read and not kept, taking no level of the thread's pool.
    /// </summary>
    [TestMethod]
    public void Rent_WhenTypeHasMoreThanMaxRetainedSlotCountMembers_ShouldCreateABufferThatIsNotKept()
    {
        TypeMetadata metadata = WideMetadataOf(MemberBuffer.MaxRetainedSlotCount + 1);
        int before = MemberBuffer.RentedCount;
        Assert.AreEqual(MemberBuffer.MaxRetainedSlotCount + 1, metadata.PropertyCount);

        MemberBuffer first = MemberBuffer.Rent(metadata);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
        Assert.IsFalse(first.IsPresent(MemberBuffer.MaxRetainedSlotCount));
        MemberBuffer.Return(first);
        MemberBuffer second = MemberBuffer.Rent(metadata);
        MemberBuffer.Return(second);

        Assert.AreNotSame(first, second);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
    }

    /// <summary>
    /// Verifies that a buffer is lent for a type whose values take exactly
    /// <see cref="MemberBuffer.MaxRetainedRawLength" /> bytes, and kept for the next read.
    /// </summary>
    [TestMethod]
    public void Rent_WhenValuesTakeMaxRetainedRawLength_ShouldLendAPooledBuffer()
    {
        TypeMetadata metadata = MetadataWithLargeValuesOf<BencodeSerializerTests.RawAtLimitModel>();
        int before = MemberBuffer.RentedCount;
        Assert.AreEqual(MemberBuffer.MaxRetainedRawLength, metadata.RawLength);

        MemberBuffer first = MemberBuffer.Rent(metadata);
        Assert.AreEqual(before + 1, MemberBuffer.RentedCount);
        MemberBuffer.Return(first);
        MemberBuffer second = MemberBuffer.Rent(metadata);
        MemberBuffer.Return(second);

        Assert.AreSame(first, second);
    }

    /// <summary>
    /// Verifies that a buffer for a type whose values take more than <see cref="MemberBuffer.MaxRetainedRawLength" />
    /// bytes is created for its read and not kept.
    /// </summary>
    [TestMethod]
    public void Rent_WhenValuesTakeMoreThanMaxRetainedRawLength_ShouldCreateABufferThatIsNotKept()
    {
        TypeMetadata metadata = MetadataWithLargeValuesOf<BencodeSerializerTests.RawBeyondLimitModel>();
        int before = MemberBuffer.RentedCount;
        Assert.AreEqual(MemberBuffer.MaxRetainedRawLength + 8, metadata.RawLength);

        MemberBuffer first = MemberBuffer.Rent(metadata);
        Assert.AreEqual(before, MemberBuffer.RentedCount);
        MemberBuffer.Return(first);
        MemberBuffer second = MemberBuffer.Rent(metadata);
        MemberBuffer.Return(second);

        Assert.AreNotSame(first, second);
    }

    /// <summary>
    /// Verifies that a buffer lent at a level that last served a smaller type grows to the larger type, with none of
    /// its members read, and that its values take their full width.
    /// </summary>
    [TestMethod]
    public void Rent_WhenTypeIsLargerThanTheLevelLastServed_ShouldGrowWithNoMemberRead()
    {
        MemberBuffer small = MemberBuffer.Rent(MetadataOf<TwoMembers>());
        small.SetPresent(0);
        small.SetPresent(1);
        MemberBuffer.Return(small);

        TypeMetadata wide = WideMetadataOf(MemberBuffer.MaxRetainedSlotCount);
        MemberBuffer large = MemberBuffer.Rent(wide);
        try
        {
            for (int slot = 0; slot < wide.PropertyCount; slot++)
                Assert.IsFalse(large.IsPresent(slot), $"Slot {slot} was read before any member was.");

            large.SetRaw(wide.RawLength - sizeof(int), int.MaxValue);
            Assert.AreEqual(int.MaxValue, large.GetRaw<int>(wide.RawLength - sizeof(int)));
        }
        finally
        {
            MemberBuffer.Return(large);
        }
    }
}
