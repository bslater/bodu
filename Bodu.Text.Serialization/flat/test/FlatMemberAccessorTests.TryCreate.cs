// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessorTests.TryCreate.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberAccessorTests
{
    /// <summary>
    /// Verifies that the accessor of a property reads and writes the property.
    /// </summary>
    [TestMethod]
    public void TryCreate_WhenMemberIsAProperty_ShouldReadAndWriteIt()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<int>).GetProperty(nameof(Holder<int>.Value))!);
        var holder = new Holder<int> { Value = 41 };

        string? text = FormatToText(accessor, holder, IgnoreCondition.Never, InvariantScalarCodec.Policy.Configuration);
        bool set = accessor.TrySetString(holder, "42", InvariantScalarCodec.Policy.Configuration);

        Assert.AreEqual("41", text);
        Assert.IsTrue(set);
        Assert.AreEqual(42, holder.Value);
    }

    /// <summary>
    /// Verifies that the accessor of a field reads and writes the field.
    /// </summary>
    [TestMethod]
    public void TryCreate_WhenMemberIsAField_ShouldReadAndWriteIt()
    {
        FlatMemberAccessor accessor = CreateAccessor(typeof(Holder<string>).GetField(nameof(Holder<string>.Field))!);
        var holder = new Holder<string> { Field = "before" };

        string? text = FormatToText(accessor, holder, IgnoreCondition.Never, InvariantScalarCodec.Policy.Configuration);
        bool set = accessor.TrySetUtf8(holder, "after"u8, InvariantScalarCodec.Policy.Configuration);

        Assert.AreEqual("before", text);
        Assert.IsTrue(set);
        Assert.AreEqual("after", holder.Field);
    }

    /// <summary>
    /// Verifies that the accessor of a property without a setter is made, for reading, when the member is described as
    /// not writable.
    /// </summary>
    [TestMethod]
    public void TryCreate_WhenMemberCannotBeWritten_ShouldReadIt()
    {
        PropertyInfo property = typeof(CountingStructure).GetProperty(nameof(CountingStructure.Reads))!;

        FlatMemberAccessor? accessor = FlatMemberAccessor.TryCreate(property, typeof(int), FlatScalarKind.ConvertibleNumber, canRead: true, canWrite: false);

        Assert.IsNotNull(accessor);
        Assert.AreEqual("0", FormatToText(accessor, new CountingStructure(), IgnoreCondition.Never, InvariantScalarCodec.Policy.Configuration));
    }
}
