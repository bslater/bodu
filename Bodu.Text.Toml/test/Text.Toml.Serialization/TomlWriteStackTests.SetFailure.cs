// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.SetFailure.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlWriteStack.SetFailure" /> records the first failure, with no path until the levels
/// around it prepend their segments, and keeps only that failure.
/// </summary>
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Verifies that a second failure leaves the first, its message and the path prepended to it, as the one thrown.
    /// </summary>
    [TestMethod]
    public void SetFailure_WhenCalledTwice_ShouldKeepTheFirstFailure()
    {
        var stack = new TomlWriteStack();
        stack.SetFailure("one");
        stack.PrependPath("first");

        TomlSerializationException ex = Fail(stack, "two");

        Assert.AreEqual("one", ex.Message);
        Assert.AreEqual("first", ex.Path);
    }

    /// <summary>
    /// Verifies that a failure at the document root, around which no level prepends a segment, has no path.
    /// </summary>
    [TestMethod]
    public void SetFailure_WhenNoSegmentIsPrepended_ShouldHaveNoPath() =>
        Assert.IsNull(Fail(new TomlWriteStack(), "failed").Path);
}
