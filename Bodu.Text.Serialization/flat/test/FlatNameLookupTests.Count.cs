// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatNameLookupTests.Count.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatNameLookupTests
{
    /// <summary>
    /// Verifies that a lookup counts every member it was made over, ASCII names and others alike.
    /// </summary>
    [TestMethod]
    public void Count_WhenLookupIsMade_ShouldBeTheNumberOfMembers()
    {
        FlatNameLookup lookup = CreateLookup(ignoreCase: true, "a", "B", U(0xE9));

        Assert.AreEqual(3, lookup.Count);
    }
}
