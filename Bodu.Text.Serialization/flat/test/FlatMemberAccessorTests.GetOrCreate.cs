// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberAccessorTests.GetOrCreate.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Reflection;

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberAccessorTests
{
    /// <summary>
    /// Verifies that the accessor of a member is made once and shared, even when it is first requested concurrently.
    /// </summary>
    [TestMethod]
    public void GetOrCreate_WhenCalledRepeatedlyForOneMember_ShouldReturnOneAccessor()
    {
        PropertyInfo property = typeof(Holder<DateOnly>).GetProperty(nameof(Holder<DateOnly>.Value))!;
        var accessors = new FlatMemberAccessor?[16];

        Parallel.For(0, accessors.Length, i => accessors[i] = FlatMemberAccessor.GetOrCreate(property, typeof(DateOnly), FlatScalarKind.DateOnly, canRead: true, canWrite: true));

        Assert.IsNotNull(accessors[0]);
        Assert.IsTrue(accessors.All(accessor => ReferenceEquals(accessor, accessors[0])));
        Assert.AreSame(accessors[0], FlatMemberAccessor.GetOrCreate(property, typeof(DateOnly), FlatScalarKind.DateOnly, canRead: true, canWrite: true));
    }

    /// <summary>
    /// Verifies that two members of one type are given two accessors, each reading its own member.
    /// </summary>
    [TestMethod]
    public void GetOrCreate_WhenMembersDiffer_ShouldReturnAnAccessorForEach()
    {
        MemberInfo property = typeof(Holder<long>).GetProperty(nameof(Holder<long>.Value))!;
        MemberInfo field = typeof(Holder<long>).GetField(nameof(Holder<long>.Field))!;
        var holder = new Holder<long> { Value = 1, Field = 2 };

        FlatMemberAccessor? propertyAccessor = FlatMemberAccessor.GetOrCreate(property, typeof(long), FlatScalarKind.ConvertibleNumber, canRead: true, canWrite: true);
        FlatMemberAccessor? fieldAccessor = FlatMemberAccessor.GetOrCreate(field, typeof(long), FlatScalarKind.ConvertibleNumber, canRead: true, canWrite: true);

        Assert.IsNotNull(propertyAccessor);
        Assert.IsNotNull(fieldAccessor);
        Assert.AreNotSame(propertyAccessor, fieldAccessor);
        Assert.AreEqual("1", FormatToText(propertyAccessor, holder, IgnoreCondition.Never, InvariantScalarCodec.Policy.Configuration));
        Assert.AreEqual("2", FormatToText(fieldAccessor, holder, IgnoreCondition.Never, InvariantScalarCodec.Policy.Configuration));
    }
}
