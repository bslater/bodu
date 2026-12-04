// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.PrependPath.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlWriteStack.PrependPath(string)" /> and <see cref="TomlWriteStack.PrependPath(int)" />
/// build the recorded failure's path from the segments the levels prepend as a failed write unwinds, innermost first.
/// </summary>
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Verifies that the path joins key segments with dots and index segments in brackets, from the outermost segment,
    /// the last prepended, to the innermost, for paths of every length up to thirty segments.
    /// </summary>
    /// <param name="segments">The number of segments prepended.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(30)]
    public void PrependPath_WhenKeysAndIndexesArePrepended_ShouldJoinThemFromTheOutermost(int segments)
    {
        var stack = new TomlWriteStack();
        stack.SetFailure("failed");

        var expected = new StringBuilder();
        for (int i = 0; i < segments; i++)
        {
            if (i % 3 == 2)
            {
                expected.Append('[').Append(i.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            else
            {
                if (expected.Length > 0)
                    expected.Append('.');

                expected.Append('k').Append(i.ToString(CultureInfo.InvariantCulture));
            }
        }

        for (int i = segments - 1; i >= 0; i--)
        {
            if (i % 3 == 2)
                stack.PrependPath(i);
            else
                stack.PrependPath("k" + i.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(expected.ToString(), Fail(stack, "other").Path);
    }

    /// <summary>
    /// Verifies that an index prepended to a path that begins with an index joins it without a dot, and a key prepended
    /// to one that begins with an index joins it without a dot too, as the path's join rules require.
    /// </summary>
    [TestMethod]
    public void PrependPath_WhenIndexesFollowEachOther_ShouldJoinThemWithoutDots()
    {
        var stack = new TomlWriteStack();
        stack.SetFailure("failed");

        stack.PrependPath(12);
        stack.PrependPath(0);
        stack.PrependPath("items");

        Assert.AreEqual("items[0][12]", Fail(stack, "other").Path);
    }

    /// <summary>
    /// Verifies that empty key segments join as the path's join rules join them: between dots when a segment follows,
    /// and as nothing when it is the last.
    /// </summary>
    [TestMethod]
    public void PrependPath_WhenAKeySegmentIsEmpty_ShouldJoinItAsThePathRulesDo()
    {
        var inner = new TomlWriteStack();
        inner.SetFailure("failed");
        inner.PrependPath("b");
        inner.PrependPath(string.Empty);
        inner.PrependPath("a");

        var last = new TomlWriteStack();
        last.SetFailure("failed");
        last.PrependPath(string.Empty);
        last.PrependPath("a");

        Assert.AreEqual("a..b", Fail(inner, "other").Path);
        Assert.AreEqual("a", Fail(last, "other").Path);
    }
}
