// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberDescriptorTests.IsAsciiName.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberDescriptorTests
{
    /// <summary>
    /// Verifies that a name of ASCII characters alone is described as ASCII.
    /// </summary>
    [TestMethod]
    public void IsAsciiName_WhenNameIsAscii_ShouldBeTrue()
    {
        var descriptor = new FlatMemberDescriptor(typeof(MemberSample).GetProperty(nameof(MemberSample.Count))!, namingPolicy: null);

        Assert.IsTrue(descriptor.IsAsciiName);
    }

    /// <summary>
    /// Verifies that a name with a character beyond ASCII is not described as ASCII.
    /// </summary>
    [TestMethod]
    public void IsAsciiName_WhenNameIsNotAscii_ShouldBeFalse()
    {
        var descriptor = new FlatMemberDescriptor(typeof(NonAsciiSample).GetProperty(nameof(NonAsciiSample.Value))!, namingPolicy: null);

        Assert.IsFalse(descriptor.IsAsciiName);
    }
}
