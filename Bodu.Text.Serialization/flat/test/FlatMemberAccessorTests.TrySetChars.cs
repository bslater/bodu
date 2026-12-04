// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessorTests.TrySetChars.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberAccessorTests
{
    /// <summary>
    /// Verifies that text the codec accepts is parsed and set on the member, a field included.
    /// </summary>
    [TestMethod]
    public void TrySetChars_WhenTextParses_ShouldSetTheMember()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<TimeSpan>).GetField(nameof(Holder<TimeSpan>.Field))!);
        var holder = new Holder<TimeSpan>();

        bool set = accessor.TrySetChars(holder, "1.02:03:04".AsSpan(), InvariantScalarCodec.Policy.Delimited);

        Assert.IsTrue(set);
        Assert.AreEqual(new TimeSpan(1, 2, 3, 4), holder.Field);
    }

    /// <summary>
    /// Verifies that text the codec declines is reported, and the member is left as it was.
    /// </summary>
    [TestMethod]
    public void TrySetChars_WhenCodecDeclines_ShouldReturnFalseAndLeaveTheMember()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<bool>).GetProperty(nameof(Holder<bool>.Value))!);
        var holder = new Holder<bool> { Value = true };

        bool set = accessor.TrySetChars(holder, "yes".AsSpan(), InvariantScalarCodec.Policy.Configuration);

        Assert.IsFalse(set);
        Assert.IsTrue(holder.Value);
    }
}
