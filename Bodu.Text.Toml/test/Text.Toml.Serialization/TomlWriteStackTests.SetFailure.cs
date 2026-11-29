// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.SetFailure.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlWriteStack.SetFailure" /> captures the path pushed through
/// <see cref="TomlWriteStack.PushPath(string)" /> and <see cref="TomlWriteStack.PushPath(int)" />, less the segments
/// popped, and keeps only the first failure.
/// </summary>
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Verifies that the path joins key segments with dots and index segments in brackets, for paths either side of
    /// the array's initial room for eight segments.
    /// </summary>
    /// <param name="segments">The number of segments pushed.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(30)]
    public void SetFailure_WhenThePathHasKeysAndIndexes_ShouldCaptureTheJoinedPath(int segments)
    {
        var stack = new TomlWriteStack();
        var expected = new System.Text.StringBuilder();
        for (int i = 0; i < segments; i++)
        {
            if (i % 3 == 2)
            {
                stack.PushPath(i);
                expected.Append('[').Append(i.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            else
            {
                stack.PushPath("k" + i.ToString(CultureInfo.InvariantCulture));
                if (expected.Length > 0)
                    expected.Append('.');

                expected.Append('k').Append(i.ToString(CultureInfo.InvariantCulture));
            }
        }

        Assert.AreEqual(expected.ToString(), Fail(stack, "failed").Path);
    }

    /// <summary>
    /// Verifies that a segment popped after its value was written is not part of the path a later failure captures.
    /// </summary>
    [TestMethod]
    public void SetFailure_WhenSegmentsWerePopped_ShouldCaptureOnlyThoseLeft()
    {
        var stack = new TomlWriteStack();
        stack.PushPath("a");
        stack.PushPath("b");
        stack.PopPath();
        stack.PushPath(4);
        stack.PushPath("c");
        stack.PopPath();

        Assert.AreEqual("a[4]", Fail(stack, "failed").Path);
    }

    /// <summary>
    /// Verifies that a second failure leaves the first, its message and its path, as the one thrown.
    /// </summary>
    [TestMethod]
    public void SetFailure_WhenCalledTwice_ShouldKeepTheFirstFailure()
    {
        var stack = new TomlWriteStack();
        stack.PushPath("first");
        stack.SetFailure("one");
        stack.PushPath("second");

        TomlSerializationException ex = Fail(stack, "two");

        Assert.AreEqual("one", ex.Message);
        Assert.AreEqual("first", ex.Path);
    }

    /// <summary>
    /// Verifies that a failure at the document root, with no segment pushed, has no path.
    /// </summary>
    [TestMethod]
    public void SetFailure_WhenThePathIsEmpty_ShouldCaptureNoPath() =>
        Assert.IsNull(Fail(new TomlWriteStack(), "failed").Path);
}
