// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessorTests.TrySetString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberAccessorTests
{
    /// <summary>
    /// Verifies that a string member is given the very string passed, rather than a copy of it.
    /// </summary>
    [TestMethod]
    public void TrySetString_WhenMemberIsAString_ShouldSetTheSameInstance()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<string>).GetProperty(nameof(Holder<string>.Value))!);
        var holder = new Holder<string>();
        string text = new('x', 3);

        bool set = accessor.TrySetString(holder, text, InvariantScalarCodec.Policy.Configuration);

        Assert.IsTrue(set);
        Assert.AreSame(text, holder.Value);
    }

    /// <summary>
    /// Verifies that a property whose setter is <see langword="init" /> is set, as reflection sets it.
    /// </summary>
    [TestMethod]
    public void TrySetString_WhenSetterIsInitOnly_ShouldSetTheMember()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(InitHolder).GetProperty(nameof(InitHolder.Value))!);
        var holder = new InitHolder();

        bool set = accessor.TrySetString(holder, "7", InvariantScalarCodec.Policy.Configuration);

        Assert.IsTrue(set);
        Assert.AreEqual(7, holder.Value);
    }

    /// <summary>
    /// Verifies that text the codec declines is reported, and the member is left as it was.
    /// </summary>
    [TestMethod]
    public void TrySetString_WhenCodecDeclines_ShouldReturnFalseAndLeaveTheMember()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<Guid>).GetProperty(nameof(Holder<Guid>.Value))!);
        Guid original = Guid.NewGuid();
        var holder = new Holder<Guid> { Value = original };

        bool set = accessor.TrySetString(holder, "not a guid", InvariantScalarCodec.Policy.Configuration);

        Assert.IsFalse(set);
        Assert.AreEqual(original, holder.Value);
    }
}
