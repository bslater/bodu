// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberEmitterTests.CreateGetter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization.Metadata;

/// <summary>
/// Verifies <see cref="MemberEmitter.CreateGetter{TValue}" />.
/// </summary>
public partial class MemberEmitterTests
{
    /// <summary>
    /// Verifies that a getter returns the value of a property and of a field of a class, as the member's type.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateGetter_WhenMemberIsOfClass_ShouldReturnValue(string way)
    {
        var instance = new Members { Number = 3, Field = 4, Text = "text" };

        Assert.AreEqual(3, Getter<Members, int>(way, nameof(Members.Number))(instance));
        Assert.AreEqual(4L, Getter<Members, long>(way, nameof(Members.Field))(instance));
        Assert.AreEqual("text", Getter<Members, string?>(way, nameof(Members.Text))(instance));
    }

    /// <summary>
    /// Verifies that a getter returns the value of a property and of a field of a boxed value type.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateGetter_WhenMemberIsOfValueType_ShouldReturnValueInTheBox(string way)
    {
        object instance = new ValueMembers { Number = 3, Field = "text" };

        Assert.AreEqual(3, Getter<ValueMembers, int>(way, nameof(ValueMembers.Number))(instance));
        Assert.AreEqual("text", Getter<ValueMembers, string?>(way, nameof(ValueMembers.Field))(instance));
    }

    /// <summary>
    /// Verifies that a getter reaches a private property.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateGetter_WhenMemberIsPrivate_ShouldReturnValue(string way)
    {
        Assert.AreEqual("private", Getter<Members, string?>(way, "Hidden")(new Members()));
    }

    /// <summary>
    /// Verifies that the getter of a virtual property calls the override of the instance's type.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateGetter_WhenPropertyIsOverridden_ShouldCallTheOverride(string way)
    {
        Assert.AreEqual("derived", Getter<Members, string>(way, nameof(Members.Overridden))(new DerivedMembers()));
    }

    /// <summary>
    /// Verifies that the exception of a property's getter comes through as it was thrown.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateGetter_WhenAccessorThrows_ShouldThrowTheSameException(string way)
    {
        Func<object, int> getter = Getter<Members, int>(way, nameof(Members.Throwing));

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = getter(new Members());
        });

        Assert.AreEqual("get", ex.Message);
    }
}
