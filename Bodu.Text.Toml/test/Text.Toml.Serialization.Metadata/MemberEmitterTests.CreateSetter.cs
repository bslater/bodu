// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberEmitterTests.CreateSetter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization.Metadata;

/// <summary>
/// Verifies <see cref="MemberEmitter.CreateSetter{TValue}" />.
/// </summary>
public partial class MemberEmitterTests
{
    /// <summary>
    /// Verifies that a setter assigns a property and a field of a class.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateSetter_WhenMemberIsOfClass_ShouldAssignValue(string way)
    {
        var instance = new Members();

        Setter<Members, int>(way, nameof(Members.Number))(instance, 3);
        Setter<Members, long>(way, nameof(Members.Field))(instance, 4);
        Setter<Members, string?>(way, nameof(Members.Text))(instance, "text");

        Assert.AreEqual(3, instance.Number);
        Assert.AreEqual(4L, instance.Field);
        Assert.AreEqual("text", instance.Text);
    }

    /// <summary>
    /// Verifies that a setter assigns a property and a field of a boxed value type in the box, not in a copy of the
    /// value.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateSetter_WhenMemberIsOfValueType_ShouldAssignInTheBox(string way)
    {
        object instance = default(ValueMembers);

        Setter<ValueMembers, int>(way, nameof(ValueMembers.Number))(instance, 3);
        Setter<ValueMembers, string?>(way, nameof(ValueMembers.Field))(instance, "text");

        Assert.AreEqual(3, ((ValueMembers)instance).Number);
        Assert.AreEqual("text", ((ValueMembers)instance).Field);
    }

    /// <summary>
    /// Verifies that a setter reaches an init-only property and a private one.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateSetter_WhenAccessorIsNotPublicOrInitOnly_ShouldAssignValue(string way)
    {
        var instance = new Members();

        Setter<Members, int>(way, nameof(Members.Initialized))(instance, 5);
        Setter<Members, string?>(way, "Hidden")(instance, "changed");

        Assert.AreEqual(5, instance.Initialized);
        Assert.AreEqual("changed", instance.HiddenView);
    }

    /// <summary>
    /// Verifies that the exception of a property's setter comes through as it was thrown.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateSetter_WhenAccessorThrows_ShouldThrowTheSameException(string way)
    {
        Action<object, int> setter = Setter<Members, int>(way, nameof(Members.Throwing));

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            setter(new Members(), 1);
        });

        Assert.AreEqual("set", ex.Message);
    }
}
