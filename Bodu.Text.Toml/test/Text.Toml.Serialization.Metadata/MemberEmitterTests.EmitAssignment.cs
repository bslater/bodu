// ---------------------------------------------------------------------------------------------------------------
// <copyright file="MemberEmitterTests.EmitAssignment.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization.Metadata;

/// <summary>
/// Verifies <see cref="MemberEmitter.EmitAssignment" />.
/// </summary>
public partial class MemberEmitterTests
{
    /// <summary>
    /// Verifies that a generated assignment assigns the members read, whether held as bytes or as references, and
    /// leaves the others as they were.
    /// </summary>
    [TestMethod]
    public void EmitAssignment_WhenMembersWereRead_ShouldAssignOnlyThose()
    {
        var instance = new Members { Number = 1, Text = "before", Field = 2 };
        Assign<Members>(instance, [nameof(Members.Number), nameof(Members.Text), nameof(Members.Field)], [("Number", 3), ("Text", "after")]);

        Assert.AreEqual(3, instance.Number);
        Assert.AreEqual("after", instance.Text);
        Assert.AreEqual(2L, instance.Field);
    }

    /// <summary>
    /// Verifies that a generated assignment assigns the members of a boxed value type in the box.
    /// </summary>
    [TestMethod]
    public void EmitAssignment_WhenTypeIsValueType_ShouldAssignInTheBox()
    {
        object instance = default(ValueMembers);
        Assign<ValueMembers>(instance, [nameof(ValueMembers.Number), nameof(ValueMembers.Field)], [("Number", 3), ("Field", "text")]);

        Assert.AreEqual(3, ((ValueMembers)instance).Number);
        Assert.AreEqual("text", ((ValueMembers)instance).Field);
    }

    /// <summary>
    /// Verifies that the exception of a property's setter comes through a generated assignment as it was thrown.
    /// </summary>
    [TestMethod]
    public void EmitAssignment_WhenAccessorThrows_ShouldThrowTheSameException()
    {
        NotSupportedException ex = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            Assign<Members>(new Members(), [nameof(Members.Throwing)], [("Throwing", 3)]);
        });

        Assert.AreEqual("set", ex.Message);
    }

    /// <summary>
    /// Assigns members of an instance through a generated assignment.
    /// </summary>
    /// <typeparam name="T">The type of the instance.</typeparam>
    /// <param name="instance">The instance, boxed when its type is a value type.</param>
    /// <param name="members">The names of the members the assignment lists.</param>
    /// <param name="read">The name and value of each member read.</param>
    private static void Assign<T>(object instance, string[] members, (string Name, object? Value)[] read)
    {
        Action<object, int[], int, byte[], object?[]> assignment = MemberEmitter.EmitAssignment(
            typeof(T), Array.ConvertAll(members, static name => FindMetadata<T>(name)!));

        _ = WithBuffer<T, bool>(read, buffer =>
        {
            buffer.Assign(assignment, instance);
            return true;
        });
    }
}
