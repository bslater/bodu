// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FlatMemberDescriptorTests.KeyState.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Serialization;

public sealed partial class FlatMemberDescriptorTests
{
    /// <summary>
    /// Verifies that a new descriptor has not yet recorded whether a writer accepts its name, and keeps the verdict it is
    /// given.
    /// </summary>
    /// <param name="state">The verdict recorded.</param>
    [TestMethod]
    [DataRow(FlatMemberDescriptor.KeyAccepted)]
    [DataRow(FlatMemberDescriptor.KeyRefused)]
    public void KeyState_WhenSet_ShouldKeepTheVerdict(int state)
    {
        var descriptor = new FlatMemberDescriptor(typeof(MemberSample).GetProperty(nameof(MemberSample.Number))!, namingPolicy: null);
        int initial = descriptor.KeyState;

        descriptor.KeyState = state;

        Assert.AreEqual(0, initial);
        Assert.AreEqual(state, descriptor.KeyState);
    }
}
