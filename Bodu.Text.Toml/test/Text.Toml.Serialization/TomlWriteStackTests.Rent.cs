// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlWriteStackTests.Rent.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace Bodu.Text.Toml.Serialization;

/// <summary>
/// Verifies that <see cref="TomlWriteStack.Rent" /> reuses the stack a write on the same thread returned, and gives a
/// new one to a write that starts while another holds it and to every other thread.
/// </summary>
public sealed partial class TomlWriteStackTests
{
    /// <summary>
    /// Verifies that the stack returned on a thread is the one the next rent on that thread takes.
    /// </summary>
    [TestMethod]
    public void Rent_WhenAStackWasReturnedOnThisThread_ShouldReuseIt()
    {
        TomlWriteStack first = TomlWriteStack.Rent();
        TomlWriteStack.Return(first);

        TomlWriteStack second = TomlWriteStack.Rent();
        TomlWriteStack.Return(second);

        Assert.AreSame(first, second);
    }

    /// <summary>
    /// Verifies that a rent made while the reused stack is held, as by a write nested in another, takes a different
    /// stack, and that both can be returned.
    /// </summary>
    [TestMethod]
    public void Rent_WhenTheReusedStackIsHeld_ShouldReturnADifferentStack()
    {
        TomlWriteStack outer = TomlWriteStack.Rent();
        TomlWriteStack inner = TomlWriteStack.Rent();
        try
        {
            Assert.AreNotSame(outer, inner);
            Assert.IsTrue(outer.TryEnterReference(this));
            Assert.IsTrue(inner.TryEnterReference(this), "The nested write saw the outer write's reference in progress.");
        }
        finally
        {
            TomlWriteStack.Return(inner);
            TomlWriteStack.Return(outer);
        }
    }

    /// <summary>
    /// Verifies that writes on many threads at once each take a stack no other thread holds.
    /// </summary>
    [TestMethod]
    public void Rent_WhenManyThreadsRent_ShouldGiveEachWriteAStackNoOtherHolds()
    {
        var held = new ConcurrentDictionary<TomlWriteStack, int>(ReferenceEqualityComparer.Instance);
        int clashes = 0;
        Parallel.For(0, 2000, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            TomlWriteStack stack = TomlWriteStack.Rent();
            if (!held.TryAdd(stack, i))
                Interlocked.Increment(ref clashes);

            Thread.SpinWait(50);
            _ = held.TryRemove(stack, out _);
            TomlWriteStack.Return(stack);
        });

        Assert.AreEqual(0, clashes);
    }
}
