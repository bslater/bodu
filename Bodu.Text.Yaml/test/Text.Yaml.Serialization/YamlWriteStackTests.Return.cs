// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlWriteStackTests.Return.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu.Text.Yaml.Serialization;

/// <summary>
/// Verifies that <see cref="YamlWriteStack.Return" /> clears the path of a stack whose write failed, so the next write
/// starts with none, and keeps none of its segments alive.
/// </summary>
public sealed partial class YamlWriteStackTests
{
    /// <summary>
    /// Verifies that a stack returned with a path and a recorded failure is taken again with neither.
    /// </summary>
    [TestMethod]
    public void Return_WhenTheWriteFailed_ShouldClearThePathAndFailure()
    {
        YamlWriteStack stack = YamlWriteStack.Rent();
        stack.PushPath("a");
        stack.PushPath(3);
        stack.SetFailure("failed");
        YamlWriteStack.Return(stack);

        YamlWriteStack reused = YamlWriteStack.Rent();
        try
        {
            Assert.AreSame(stack, reused);
            Assert.IsFalse(reused.HasFailure);
            Assert.IsNull(Fail(reused, "next").Path);
        }
        finally
        {
            YamlWriteStack.Return(reused);
        }
    }

    /// <summary>
    /// Verifies that the key segments a failed write left are collectible once the stack is returned.
    /// </summary>
    [TestMethod]
    public void Return_WhenThePathHeldKeys_ShouldNotKeepThemAlive()
    {
        WeakReference tracked = FailWithKeyAndReturn();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(tracked.IsAlive, "The key segment is still reachable after the stack was returned.");
    }

    /// <summary>
    /// Fails a write that holds a key path segment, returns its stack, and returns a weak reference to the key.
    /// </summary>
    /// <returns>The weak reference.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference FailWithKeyAndReturn()
    {
        YamlWriteStack stack = YamlWriteStack.Rent();
        string segment = new('s', 8);
        stack.PushPath(segment);
        stack.SetFailure("failed");
        YamlWriteStack.Return(stack);
        return new WeakReference(segment);
    }
}
