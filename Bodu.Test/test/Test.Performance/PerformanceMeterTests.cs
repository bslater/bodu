// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceMeterTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Test.Performance;

/// <summary>
/// Verifies <see cref="PerformanceMeter" />, which times an operation against a reference and counts what it allocates.
/// </summary>
[TestClass]
public sealed class PerformanceMeterTests
{
    /// <summary>The number of steps of <see cref="Spin" /> a unit of work takes, some tens of microseconds.</summary>
    private const int UnitOfWork = 20_000;

    /// <summary>Holds the result of <see cref="Spin" />, so that its loop is not removed.</summary>
    private static ulong s_result;

    /// <summary>
    /// Verifies that an operation of three units of work is measured at about three times a reference of one unit.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Regression)]
    [TestCategory(TestCategories.Performance)]
    public void Measure_WhenOperationDoesThreeTimesTheWork_ShouldReportTheRatio()
    {
        PerformanceMeasurement measurement = PerformanceMeter.Measure(() => Spin(3 * UnitOfWork), () => Spin(UnitOfWork));

        Assert.IsInRange(2.0, 4.0, measurement.Ratio);
        Assert.IsGreaterThan(0.0, measurement.ReferenceNanoseconds);
        Assert.AreEqual(measurement.OperationNanoseconds / measurement.ReferenceNanoseconds, measurement.Ratio);
    }

    /// <summary>
    /// Verifies that the bytes an operation allocates on its own thread are counted per call, and that an operation
    /// that allocates nothing is measured at zero.
    /// </summary>
    [TestMethod]
    public void MeasureAllocation_WhenOperationAllocates_ShouldReportTheBytesOfOneCall()
    {
        object? kept = null;

        long none = PerformanceMeter.MeasureAllocation(() => Spin(1));
        long array = PerformanceMeter.MeasureAllocation(() => kept = new byte[1_000]);

        GC.KeepAlive(kept);
        Assert.AreEqual(0, none);
        Assert.IsInRange(1_000, 1_100, array);
    }

    /// <summary>
    /// Verifies that a <see langword="null" /> operation or reference throws <see cref="ArgumentNullException" /> naming
    /// the parameter.
    /// </summary>
    [TestMethod]
    public void Measure_WhenAnActionIsNull_ShouldThrowArgumentNullException()
    {
        ArgumentNullException operation = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = PerformanceMeter.Measure(null!, () => { });
        });
        ArgumentNullException reference = Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = PerformanceMeter.Measure(() => { }, null!);
        });

        Assert.AreEqual("operation", operation.ParamName);
        Assert.AreEqual("reference", reference.ParamName);
    }

    /// <summary>
    /// Runs a number of dependent steps, each of which waits for the one before it.
    /// </summary>
    /// <param name="steps">The number of steps.</param>
    internal static void Spin(int steps)
    {
        ulong state = 1;
        for (int i = 0; i < steps; i++)
            state = (state * 6_364_136_223_846_793_005UL) + 1_442_695_040_888_963_407UL;

        s_result = state;
    }
}
