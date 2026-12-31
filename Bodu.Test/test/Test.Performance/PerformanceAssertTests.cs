// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceAssertTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;

namespace Bodu.Test.Performance;

/// <summary>
/// Verifies <see cref="PerformanceAssert" />, which fails a test whose operation is slower than its budget allows or
/// allocates more.
/// </summary>
[TestClass]
public sealed class PerformanceAssertTests
{
    /// <summary>The number of steps of the reference, some tens of microseconds.</summary>
    private const int UnitOfWork = 20_000;

    /// <summary>
    /// Verifies that an operation that takes as long as its reference, and allocates nothing, is within a budget of
    /// twice the time and no bytes.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    [TestCategory(TestCategories.Performance)]
    public void IsWithinBudget_WhenOperationMeetsItsLimits_ShouldReturnTheMeasurement()
    {
        PerformanceMeasurement measurement = PerformanceAssert.IsWithinBudget(
            new PerformanceBudget("same work", () => PerformanceMeterTests.Spin(UnitOfWork), () => PerformanceMeterTests.Spin(UnitOfWork), 2.0, 0),
            typeof(object).Assembly);

        Assert.IsLessThanOrEqualTo(2.0, measurement.Ratio);
        Assert.AreEqual(0, measurement.AllocatedBytes);
    }

    /// <summary>
    /// Verifies that an operation three times as slow as its reference fails a budget of twice the time, and that the
    /// failure names the budget, the ratio allowed and the way to read it.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    [TestCategory(TestCategories.Performance)]
    public void IsWithinBudget_WhenOperationIsTooSlow_ShouldFail()
    {
        AssertFailedException ex = Assert.ThrowsExactly<AssertFailedException>(() =>
        {
            _ = PerformanceAssert.IsWithinBudget(
                new PerformanceBudget("three units", () => PerformanceMeterTests.Spin(3 * UnitOfWork), () => PerformanceMeterTests.Spin(UnitOfWork), 2.0, 0),
                typeof(object).Assembly);
        });

        Assert.Contains("three units", ex.Message);
        Assert.Contains("times its reference", ex.Message);
        Assert.Contains("2.00", ex.Message);
    }

    /// <summary>
    /// Verifies that an operation that allocates more than its budget allows fails, however fast it is, and that the
    /// failure gives the bytes allowed.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    [TestCategory(TestCategories.Performance)]
    public void IsWithinBudget_WhenOperationAllocatesTooMuch_ShouldFail()
    {
        object? kept = null;

        AssertFailedException ex = Assert.ThrowsExactly<AssertFailedException>(() =>
        {
            _ = PerformanceAssert.IsWithinBudget(
                new PerformanceBudget("an array", () => kept = new byte[1_000], () => PerformanceMeterTests.Spin(UnitOfWork), 2.0, 999),
                typeof(object).Assembly);
        });

        GC.KeepAlive(kept);
        Assert.Contains("an array", ex.Message);
        Assert.Contains("999", ex.Message);
    }

    /// <summary>
    /// Verifies that a library compiled without optimizations makes the test inconclusive, before anything is measured.
    /// </summary>
    [TestMethod]
    public void IsWithinBudget_WhenLibraryIsNotOptimized_ShouldBeInconclusive()
    {
        var name = new AssemblyName("Bodu.Test.Performance.Unoptimized");
        ConstructorInfo constructor = typeof(DebuggableAttribute).GetConstructor([typeof(DebuggableAttribute.DebuggingModes)])!;
        AssemblyBuilder unoptimized = AssemblyBuilder.DefineDynamicAssembly(
            name, AssemblyBuilderAccess.Run, [new CustomAttributeBuilder(constructor, [DebuggableAttribute.DebuggingModes.DisableOptimizations])]);
        int calls = 0;

        _ = Assert.ThrowsExactly<AssertInconclusiveException>(() =>
        {
            _ = PerformanceAssert.IsWithinBudget(new PerformanceBudget("never run", () => calls++, () => calls++, 1.0, 0), unoptimized);
        });

        Assert.AreEqual(0, calls);
    }

    /// <summary>
    /// Verifies that a <see langword="null" /> budget or library throws <see cref="ArgumentNullException" /> naming the
    /// parameter.
    /// </summary>
    [TestMethod]
    public void IsWithinBudget_WhenAnArgumentIsNull_ShouldThrowArgumentNullException()
    {
        ArgumentNullException budget = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = PerformanceAssert.IsWithinBudget(null!, typeof(object).Assembly);
        });
        ArgumentNullException library = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = PerformanceAssert.IsWithinBudget(new PerformanceBudget("row", () => { }, () => { }, 1.0, 0), null!);
        });

        Assert.AreEqual("budget", budget.ParamName);
        Assert.AreEqual("library", library.ParamName);
    }

    /// <summary>
    /// Verifies that an operation whose first run compiles no more methods than it may passes, and that the number
    /// compiled is returned.
    /// </summary>
    [TestMethod]
    public void FirstUseCompilesAtMost_WhenOperationMeetsItsLimit_ShouldReturnTheNumberCompiled()
    {
        int compiled = PerformanceAssert.FirstUseCompilesAtMost(1_000, CreateCatalog, typeof(object).Assembly);

        Assert.IsGreaterThan(1, compiled);
    }

    /// <summary>
    /// Verifies that an operation whose first run compiles more methods than it may fails the test.
    /// </summary>
    [TestMethod]
    public void FirstUseCompilesAtMost_WhenOperationIsOverItsLimit_ShouldFail()
    {
        _ = Assert.ThrowsExactly<AssertFailedException>(() =>
        {
            _ = PerformanceAssert.FirstUseCompilesAtMost(1, CreateCatalog, typeof(object).Assembly);
        });
    }

    /// <summary>
    /// Creates a small catalog, which needs its constructors and setters compiled.
    /// </summary>
    private static void CreateCatalog() =>
        _ = PerformanceCatalog.Create(1);
}
