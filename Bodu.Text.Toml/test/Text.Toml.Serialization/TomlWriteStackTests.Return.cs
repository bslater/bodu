// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.Return.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlWriteStack.Return" /> clears a stack whose write failed, so the next write starts with
/// no reference in progress and no failure, its path among them, and keeps none of the last write's values alive.
/// </summary>
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Verifies that a stack returned with references in progress past the scan limit and a recorded failure with a
    /// path is taken again with none of them.
    /// </summary>
    [TestMethod]
    public void Return_WhenTheWriteFailed_ShouldClearTheReferencesAndFailure()
    {
        TomlWriteStack stack = TomlWriteStack.Rent();
        object[] references = Enter(stack, TomlWriteStack.ReferenceScanLimit + 4);
        stack.SetFailure("failed");
        stack.PrependPath(3);
        stack.PrependPath("a");
        TomlWriteStack.Return(stack);

        TomlWriteStack reused = TomlWriteStack.Rent();
        try
        {
            Assert.AreSame(stack, reused);
            Assert.IsFalse(reused.HasFailure);
            for (int i = 0; i < references.Length; i++)
                Assert.IsTrue(reused.TryEnterReference(references[i]), $"Reference {i} was still in progress.");

            Assert.IsNull(Fail(reused, "next").Path);
        }
        finally
        {
            TomlWriteStack.Return(reused);
        }
    }

    /// <summary>
    /// Verifies that the references a failed write left, and the key its failure's path holds, are collectible once
    /// the stack is returned.
    /// </summary>
    [TestMethod]
    public void Return_WhenTheStackHeldValues_ShouldNotKeepThemAlive()
    {
        WeakReference[] tracked = FailAndReturn();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        for (int i = 0; i < tracked.Length; i++)
            Assert.IsFalse(tracked[i].IsAlive, $"Value {i} is still reachable after the stack was returned.");
    }

    /// <summary>
    /// Fails a write that holds references in progress, before and past the scan limit, with a key in its failure's
    /// path, returns its stack, and returns weak references to the values.
    /// </summary>
    /// <returns>The weak references.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] FailAndReturn()
    {
        TomlWriteStack stack = TomlWriteStack.Rent();
        string segment = new('s', 8);
        object[] references = Enter(stack, TomlWriteStack.ReferenceScanLimit + 3);
        stack.SetFailure("failed");
        stack.PrependPath(segment);
        TomlWriteStack.Return(stack);

        return [new WeakReference(segment), new WeakReference(references[0]), new WeakReference(references[^1])];
    }
}
