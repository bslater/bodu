// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberBufferTests.IsPresent.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Bencode.Serialization.Converters;

/// <summary>
/// Verifies <see cref="MemberBuffer.IsPresent(int)" />, with <see cref="MemberBuffer.SetPresent(int)" /> and the
/// generation that tells the members of one object from those of the next.
/// </summary>
public partial class MemberBufferTests
{
    /// <summary>
    /// Verifies that a member recorded as read is reported as read, and no other member is.
    /// </summary>
    [TestMethod]
    public void IsPresent_WhenOneMemberWasRead_ShouldReportOnlyThatMember()
    {
        MemberBuffer buffer = MemberBuffer.Rent(MetadataOf<TwoMembers>());
        try
        {
            buffer.SetPresent(1);

            Assert.IsFalse(buffer.IsPresent(0));
            Assert.IsTrue(buffer.IsPresent(1));
        }
        finally
        {
            MemberBuffer.Return(buffer);
        }
    }

    /// <summary>
    /// Verifies that the members an earlier object read are not reported as read for the next object the buffer holds
    /// once the generation has passed the largest <see cref="int" /> and become negative.
    /// </summary>
    [TestMethod]
    public void IsPresent_WhenGenerationPassesIntMaxValue_ShouldNotReportEarlierMembers()
    {
        MemberBuffer buffer = MemberBuffer.Rent(MetadataOf<TwoMembers>());
        buffer.Generation = int.MaxValue;
        buffer.SetPresent(0);
        MemberBuffer.Return(buffer);

        MemberBuffer next = MemberBuffer.Rent(MetadataOf<TwoMembers>());
        try
        {
            Assert.AreSame(buffer, next);
            Assert.AreEqual(int.MinValue, next.Generation);
            Assert.IsFalse(next.IsPresent(0));
        }
        finally
        {
            MemberBuffer.Return(next);
        }
    }

    /// <summary>
    /// Verifies that when the generation wraps around to zero, the members read in every earlier generation are
    /// cleared, so that a member read in generation one is not reported as read when the count starts again at one.
    /// </summary>
    [TestMethod]
    public void IsPresent_WhenGenerationWrapsToZero_ShouldNotReportMembersOfEarlierGenerations()
    {
        MemberBuffer buffer = MemberBuffer.Rent(MetadataOf<TwoMembers>());
        buffer.Generation = 1;
        buffer.SetPresent(0);
        MemberBuffer.Return(buffer);
        buffer.Generation = -1;

        MemberBuffer next = MemberBuffer.Rent(MetadataOf<TwoMembers>());
        try
        {
            Assert.AreSame(buffer, next);
            Assert.AreEqual(1, next.Generation);
            Assert.IsFalse(next.IsPresent(0));
        }
        finally
        {
            MemberBuffer.Return(next);
        }
    }

    /// <summary>
    /// Verifies that a buffer that is never lent, as one a population keeps, reports no member as read until one is
    /// recorded.
    /// </summary>
    [TestMethod]
    public void IsPresent_WhenBufferIsNeverLent_ShouldReportOnlyRecordedMembers()
    {
        var buffer = new MemberBuffer(MetadataOf<TwoMembers>());

        Assert.IsFalse(buffer.IsPresent(0));
        buffer.SetPresent(0);
        Assert.IsTrue(buffer.IsPresent(0));
        Assert.IsFalse(buffer.IsPresent(1));
    }
}
