// ---------------------------------------------------------------------------------------------------------------
// <copyright file="FirstUseMeterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace Bodu.Test.Performance;

/// <summary>
/// Verifies <see cref="FirstUseMeter" />.
/// </summary>
/// <remarks>
/// The tests count the runs of one operation, so they do not run at the same time.
/// </remarks>
[TestClass]
[DoNotParallelize]
public sealed class FirstUseMeterTests
{
    /// <summary>The number of times <see cref="CallThree" /> has run in this copy of the assembly.</summary>
    private static int s_runs;

    /// <summary>
    /// Verifies that the methods an operation needs are counted each time, although the process has compiled them
    /// before, and that they include the operation's own.
    /// </summary>
    [TestMethod]
    public void CountCompiledMethods_WhenOperationRanBefore_ShouldCountItsMethodsAgain()
    {
        CallThree();

        int first = FirstUseMeter.CountCompiledMethods(CallThree);
        int second = FirstUseMeter.CountCompiledMethods(CallThree);

        Assert.IsGreaterThanOrEqualTo(4, first);
        Assert.AreEqual(first, second);
    }

    /// <summary>
    /// Verifies that the measured run uses a copy of the operation's assembly, so that its static state is not that of
    /// the running test, which sees only the run that precedes it.
    /// </summary>
    [TestMethod]
    public void CountCompiledMethods_WhenOperationChangesStaticState_ShouldChangeItOnlyOnceInTheTestsOwnCopy()
    {
        int before = Volatile.Read(ref s_runs);

        _ = FirstUseMeter.CountCompiledMethods(CallThree);

        Assert.AreEqual(before + 1, Volatile.Read(ref s_runs));
    }

    /// <summary>
    /// Verifies that an operation that belongs to an object, which the copy could not see, is refused.
    /// </summary>
    [TestMethod]
    public void CountCompiledMethods_WhenOperationIsNotStatic_ShouldThrowArgumentException()
    {
        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = FirstUseMeter.CountCompiledMethods(new object[1].Initialize);
        });

        Assert.AreEqual("operation", ex.ParamName);
    }

    /// <summary>
    /// Verifies that a missing operation is refused.
    /// </summary>
    [TestMethod]
    public void CountCompiledMethods_WhenOperationIsNull_ShouldThrowArgumentNullException()
    {
        ArgumentNullException ex = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = FirstUseMeter.CountCompiledMethods(null!);
        });

        Assert.AreEqual("operation", ex.ParamName);
    }

    /// <summary>
    /// Calls three methods that are not inlined.
    /// </summary>
    private static void CallThree()
    {
        Interlocked.Increment(ref s_runs);
        First();
        Second();
        Third();
    }

    /// <summary>Does nothing.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void First()
    {
    }

    /// <summary>Does nothing.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Second()
    {
    }

    /// <summary>Does nothing.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Third()
    {
    }
}
