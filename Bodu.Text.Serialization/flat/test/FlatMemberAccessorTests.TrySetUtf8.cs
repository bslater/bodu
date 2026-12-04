// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessorTests.TrySetUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberAccessorTests
{
    /// <summary>
    /// Verifies that UTF-8 text the codec accepts is parsed and set on the member.
    /// </summary>
    [TestMethod]
    public void TrySetUtf8_WhenTextParses_ShouldSetTheMember()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<double?>).GetProperty(nameof(Holder<double?>.Value))!);
        var holder = new Holder<double?>();

        bool set = accessor.TrySetUtf8(holder, "-1.5e3"u8, InvariantScalarCodec.Policy.Configuration);

        Assert.IsTrue(set);
        Assert.AreEqual(-1500.0, holder.Value);
    }

    /// <summary>
    /// Verifies that UTF-8 text the codec declines is reported, and the member is left as it was, for the binders to
    /// convert the text through the string codec.
    /// </summary>
    [TestMethod]
    public void TrySetUtf8_WhenCodecDeclines_ShouldReturnFalseAndLeaveTheMember()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<int>).GetProperty(nameof(Holder<int>.Value))!);
        var holder = new Holder<int> { Value = 3 };

        bool set = accessor.TrySetUtf8(holder, "three"u8, InvariantScalarCodec.Policy.Configuration);

        Assert.IsFalse(set);
        Assert.AreEqual(3, holder.Value);
    }

    /// <summary>
    /// Verifies that the setter of a structure's property runs on the boxed structure itself, as reflection runs it, so
    /// that the box holds the value set.
    /// </summary>
    [TestMethod]
    public void TrySetUtf8_WhenOwnerIsAStructure_ShouldSetTheBoxAsReflectionDoes()
    {
        PropertyInfo property = typeof(CountingStructure).GetProperty(nameof(CountingStructure.Value))!;
        FlatMemberAccessor accessor = CreateAccessor(property);
        object viaAccessor = new CountingStructure();
        object viaReflection = new CountingStructure();

        bool set = accessor.TrySetUtf8(viaAccessor, "5"u8, InvariantScalarCodec.Policy.Configuration);
        property.SetValue(viaReflection, 5);

        Assert.IsTrue(set);
        Assert.AreEqual(5, ((CountingStructure)viaAccessor).Peek());
        Assert.AreEqual(((CountingStructure)viaReflection).Peek(), ((CountingStructure)viaAccessor).Peek());
    }

    /// <summary>
    /// Verifies that an exception a property's setter throws reaches the caller wrapped in a
    /// <see cref="TargetInvocationException" />, with the message and inner exception reflection gives it.
    /// </summary>
    [TestMethod]
    public void TrySetUtf8_WhenSetterThrows_ShouldThrowTargetInvocationExceptionAsReflectionDoes()
    {
        PropertyInfo property = typeof(ThrowingHolder).GetProperty(nameof(ThrowingHolder.Value))!;
        FlatMemberAccessor accessor = CreateAccessor(property);
        var holder = new ThrowingHolder();

        var expected = Assert.ThrowsExactly<TargetInvocationException>(() =>
        {
            property.SetValue(holder, 9);
        });
        var actual = Assert.ThrowsExactly<TargetInvocationException>(() =>
        {
            _ = accessor.TrySetUtf8(holder, "9"u8, InvariantScalarCodec.Policy.Configuration);
        });

        Assert.AreEqual(expected.Message, actual.Message);
        Assert.IsNotNull(actual.InnerException);
        Assert.IsInstanceOfType<InvalidOperationException>(actual.InnerException);
        Assert.AreEqual(expected.InnerException!.Message, actual.InnerException.Message);
    }
}
