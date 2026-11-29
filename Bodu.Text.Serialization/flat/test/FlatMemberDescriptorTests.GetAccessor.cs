// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberDescriptorTests.GetAccessor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberDescriptorTests
{
    /// <summary>
    /// Verifies that a scalar member is given a typed accessor, the same one on every call and for every descriptor of
    /// the member, that reads and writes it.
    /// </summary>
    [TestMethod]
    public void GetAccessor_WhenMemberIsScalar_ShouldReturnOneSharedAccessor()
    {
        var descriptor = new FlatMemberDescriptor(typeof(MemberSample).GetProperty(nameof(MemberSample.MaybeDay))!, namingPolicy: null);
        var other = new FlatMemberDescriptor(typeof(MemberSample).GetProperty(nameof(MemberSample.MaybeDay))!, NamingPolicy.CamelCase);
        var sample = new MemberSample();

        FlatMemberAccessor? accessor = descriptor.GetAccessor();

        Assert.IsNotNull(accessor);
        Assert.AreSame(accessor, descriptor.GetAccessor());
        Assert.AreSame(accessor, other.GetAccessor());
        Assert.IsTrue(accessor.TrySetString(sample, "2024-02-29", InvariantScalarCodec.Policy.Delimited));
        Assert.AreEqual(new DateOnly(2024, 2, 29), sample.MaybeDay);
    }

    /// <summary>
    /// Verifies that a member that is not a scalar is given no accessor, and is left to reflection.
    /// </summary>
    [TestMethod]
    public void GetAccessor_WhenMemberIsNotScalar_ShouldReturnNull()
    {
        var descriptor = new FlatMemberDescriptor(typeof(NonAsciiSample).GetProperty(nameof(NonAsciiSample.Items))!, namingPolicy: null);

        Assert.IsNull(descriptor.GetAccessor());
        Assert.IsNull(descriptor.GetAccessor());
    }
}
