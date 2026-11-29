// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberCacheTests.GetLookup.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberCacheTests
{
    /// <summary>
    /// Verifies that a type's name lookup is made once for each way of comparing names, and then shared.
    /// </summary>
    [TestMethod]
    public void GetLookup_WhenCalledTwiceForATypeAndComparison_ShouldReturnTheSameLookup()
    {
        var cache = new FlatMemberCache();
        FlatMemberDescriptor[] members = cache.GetMembers(typeof(PlainSample), includeFields: false, namingPolicy: null, CreateDuplicateNameException);

        FlatNameLookup ordinal = cache.GetLookup(typeof(PlainSample), members, ignoreCase: false);
        FlatNameLookup ignoringCase = cache.GetLookup(typeof(PlainSample), members, ignoreCase: true);

        Assert.AreSame(ordinal, cache.GetLookup(typeof(PlainSample), members, ignoreCase: false));
        Assert.AreSame(ignoringCase, cache.GetLookup(typeof(PlainSample), members, ignoreCase: true));
        Assert.AreNotSame(ordinal, ignoringCase);
        Assert.AreEqual(members.Length, ordinal.Count);
    }

    /// <summary>
    /// Verifies that each lookup compares names as it was asked to: ordinally, or ignoring case.
    /// </summary>
    [TestMethod]
    public void GetLookup_WhenComparisonDiffers_ShouldMatchKeysAccordingly()
    {
        var cache = new FlatMemberCache();
        FlatMemberDescriptor[] members = cache.GetMembers(typeof(PlainSample), includeFields: false, namingPolicy: null, CreateDuplicateNameException);
        int[] matches = new int[members.Length];

        int ordinalCount = cache.GetLookup(typeof(PlainSample), members, ignoreCase: false).Match("COUNT"u8, hint: 0, matches);
        int ignoringCaseCount = cache.GetLookup(typeof(PlainSample), members, ignoreCase: true).Match("COUNT"u8, hint: 0, matches);

        Assert.AreEqual(0, ordinalCount);
        Assert.AreEqual(1, ignoringCaseCount);
        Assert.AreEqual(1, matches[0]);
    }
}
