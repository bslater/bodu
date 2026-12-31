// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceAssert.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Reflection;
using Bodu.Test.Diagnostics;

namespace Bodu.Test.Performance;

/// <summary>
/// Fails a test whose operation is slower than its <see cref="PerformanceBudget" /> allows, or allocates more.
/// </summary>
/// <remarks>
/// A test that calls it is tagged with <see cref="TestCategories.Regression" /> and
/// <see cref="TestCategories.Performance" />, so that it runs in CI, stays out of the default build run, and stays out
/// of a coverage run, whose instrumentation slows the library but not the reference.
/// </remarks>
public static class PerformanceAssert
{
    /// <summary>The number of times an operation over a limit is measured before the test fails.</summary>
    private const int Attempts = 3;

    /// <summary>
    /// Asserts that an operation is within its budget.
    /// </summary>
    /// <param name="budget">The operation and its limits.</param>
    /// <param name="library">
    /// The assembly whose code the operation runs. When it was compiled without optimizations the test is inconclusive,
    /// because the limits hold only for an optimized build.
    /// </param>
    /// <returns>The measurement, which a test writes to its output so that its limits can be reviewed.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="budget" /> or <paramref name="library" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="AssertInconclusiveException">
    /// <paramref name="library" /> was compiled without optimizations.
    /// </exception>
    /// <exception cref="AssertFailedException">
    /// The operation takes longer than its budget allows, or allocates more, in every attempt.
    /// </exception>
    /// <remarks>
    /// An operation over a limit is measured again, because a machine that is busy for the whole of one measurement can
    /// still make it look slow; a real slowdown is over the limit every time.
    /// </remarks>
    public static PerformanceMeasurement IsWithinBudget(PerformanceBudget budget, Assembly library)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(library);
        OptimizedCode.Require(library);

        // Each side keeps its own fastest time over the attempts. Keeping the smallest ratio instead would favor an attempt
        // that found the reference slow.
        PerformanceMeasurement best = PerformanceMeter.Measure(budget.Operation, budget.Reference);
        for (int attempt = 1; attempt < Attempts && !IsMet(budget, best); attempt++)
        {
            PerformanceMeasurement next = PerformanceMeter.Measure(budget.Operation, budget.Reference);
            best = new PerformanceMeasurement(
                Math.Min(best.OperationNanoseconds, next.OperationNanoseconds),
                Math.Min(best.ReferenceNanoseconds, next.ReferenceNanoseconds),
                Math.Min(best.AllocatedBytes, next.AllocatedBytes));
        }

        if (!IsMet(budget, best))
        {
            Assert.Fail(string.Create(
                CultureInfo.InvariantCulture,
                $"{budget.Name} took {best}; its budget is {budget.MaximumRatio:F2} times its reference and {budget.MaximumAllocatedBytes} bytes."));
        }

        return best;
    }

    /// <summary>
    /// Asserts that an operation compiles no more methods than it may the first time it runs.
    /// </summary>
    /// <param name="maximum">The most methods the first run may compile.</param>
    /// <param name="operation">
    /// The operation, a static method, as <see cref="FirstUseMeter.CountCompiledMethods" /> requires.
    /// </param>
    /// <param name="library">
    /// The assembly whose code the operation runs. When it was compiled without optimizations the test is inconclusive,
    /// because an unoptimized build has other methods to compile.
    /// </param>
    /// <returns>The number compiled, which a test writes to its output so that its limit can be reviewed.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="operation" /> or <paramref name="library" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="operation" /> is not a static method.</exception>
    /// <exception cref="AssertInconclusiveException">
    /// <paramref name="library" /> was compiled without optimizations.
    /// </exception>
    /// <exception cref="AssertFailedException">The first run compiles more methods than it may.</exception>
    public static int FirstUseCompilesAtMost(int maximum, Action operation, Assembly library)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(library);
        OptimizedCode.Require(library);

        int compiled = FirstUseMeter.CountCompiledMethods(operation);
        Assert.IsLessThanOrEqualTo(maximum, compiled, "The first use compiles more methods than its budget allows.");
        return compiled;
    }

    /// <summary>
    /// Determines whether a measurement is within a budget.
    /// </summary>
    /// <param name="budget">The budget.</param>
    /// <param name="measurement">The measurement.</param>
    /// <returns><see langword="true" /> when it is over neither limit.</returns>
    private static bool IsMet(PerformanceBudget budget, PerformanceMeasurement measurement) =>
        measurement.Ratio <= budget.MaximumRatio && measurement.AllocatedBytes <= budget.MaximumAllocatedBytes;
}
