// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberEmitterTests.CreateFactory.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Serialization.Converters;

namespace Bodu.Text.Toml.Serialization.Metadata;

/// <summary>
/// Verifies <see cref="MemberEmitter.CreateFactory(Type, System.Reflection.ConstructorInfo?)" />.
/// </summary>
public partial class MemberEmitterTests
{
    /// <summary>
    /// Verifies that a class is constructed through its parameterless constructor.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateFactory_WhenTypeIsClass_ShouldConstructInstance(string way)
    {
        Assert.IsInstanceOfType<Members>(Factory<Members>(way)(null!));
    }

    /// <summary>
    /// Verifies that a value type that declares a parameterless constructor is constructed through it, and one that
    /// does not is made as its default.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateFactory_WhenTypeIsValueType_ShouldRunConstructorOnlyWhenDeclared(string way)
    {
        Assert.AreEqual(7, ((ConstructedValue)Factory<ConstructedValue>(way)(null!)).Number);
        Assert.AreEqual(default, (ValueMembers)Factory<ValueMembers>(way)(null!));
    }

    /// <summary>
    /// Verifies that the exception of a parameterless constructor comes through as it was thrown.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateFactory_WhenConstructorThrows_ShouldThrowTheSameException(string way)
    {
        Func<MemberBuffer, object> factory = Factory<ThrowingConstruction>(way);

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = factory(null!);
        });

        Assert.AreEqual("construct", ex.Message);
    }

    /// <summary>
    /// Verifies that a constructor's parameters take the values of the members read, one of them boxed for a
    /// parameter of another type, and that a parameter no member is bound to takes its default.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateFactory_WhenMembersWereRead_ShouldPassTheirValues(string way)
    {
        Func<MemberBuffer, object> factory = Factory<Parameterized>(way, 1, "default", null, 100);

        var instance = (Parameterized)WithBuffer<Parameterized, object>([("Number", 3), ("Text", "text"), ("Widened", 9)], factory);

        Assert.AreEqual(3, instance.Number);
        Assert.AreEqual("text", instance.Text);
        Assert.AreEqual(9, instance.Widened);
        Assert.AreEqual(103, instance.Total);
    }

    /// <summary>
    /// Verifies that a parameter bound to a member that was not read takes its default, and that a null default
    /// passes the default of a value type.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateFactory_WhenMembersWereNotRead_ShouldPassDefaults(string way)
    {
        Func<MemberBuffer, object> factory = Factory<Parameterized>(way, 1, "default", null, null);

        var instance = (Parameterized)WithBuffer<Parameterized, object>([], factory);

        Assert.AreEqual(1, instance.Number);
        Assert.AreEqual("default", instance.Text);
        Assert.AreEqual(-1, instance.Widened);
        Assert.AreEqual(1, instance.Total);
    }

    /// <summary>
    /// Verifies that a member's value that does not convert to the type of its parameter fails with the exception of
    /// the cast.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateFactory_WhenArgumentDoesNotConvert_ShouldThrowInvalidCastException(string way)
    {
        Func<MemberBuffer, object> factory = Factory<Mismatched>(way, default(DateOnly));

        Assert.ThrowsExactly<InvalidCastException>(() =>
        {
            _ = WithBuffer<Mismatched, object>([("Text", "text")], factory);
        });
    }

    /// <summary>
    /// Verifies that the exception of a constructor with parameters comes through as it was thrown.
    /// </summary>
    /// <param name="way">The way the delegate is made.</param>
    [TestMethod]
    [DataRow(Emitted)]
    [DataRow(Reflected)]
    public void CreateFactory_WhenConstructorWithParametersThrows_ShouldThrowTheSameException(string way)
    {
        Func<MemberBuffer, object> factory = Factory<Parameterized>(way, 1, null, null, 0);

        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            _ = WithBuffer<Parameterized, object>([("Number", -1)], factory);
        });

        Assert.AreEqual("negative", ex.Message);
    }
}
