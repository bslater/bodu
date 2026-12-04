// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberDescriptorTests.NameUtf8.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberDescriptorTests
{
    /// <summary>
    /// Verifies that the UTF-8 name is the encoding of the name the member is written under: the attribute's name, the
    /// naming policy's, or the member's own.
    /// </summary>
    [TestMethod]
    public void NameUtf8_WhenMemberIsRenamed_ShouldEncodeTheWrittenName()
    {
        var renamed = new FlatMemberDescriptor(typeof(MemberSample).GetProperty(nameof(MemberSample.Count))!, NamingPolicy.CamelCase);
        var converted = new FlatMemberDescriptor(typeof(MemberSample).GetProperty(nameof(MemberSample.MaybeDay))!, NamingPolicy.SnakeCaseUpper);
        var plain = new FlatMemberDescriptor(typeof(MemberSample).GetProperty(nameof(MemberSample.Number))!, namingPolicy: null);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("CUSTOM_KEY"), renamed.NameUtf8);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(converted.Name), converted.NameUtf8);
        Assert.AreEqual("MAYBE_DAY", converted.Name);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(nameof(MemberSample.Number)), plain.NameUtf8);
    }

    /// <summary>
    /// Verifies that a name beyond ASCII is encoded as UTF-8, each character to its bytes.
    /// </summary>
    [TestMethod]
    public void NameUtf8_WhenNameIsNotAscii_ShouldEncodeItAsUtf8()
    {
        var descriptor = new FlatMemberDescriptor(typeof(NonAsciiSample).GetProperty(nameof(NonAsciiSample.Value))!, namingPolicy: null);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(descriptor.Name), descriptor.NameUtf8);
        Assert.AreEqual(descriptor.Name.Length + 1, descriptor.NameUtf8.Length);
    }
}
