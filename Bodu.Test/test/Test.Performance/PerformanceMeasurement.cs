// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceMeasurement.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Test.Performance;

/// <summary>
/// Represents what <see cref="PerformanceMeter" /> measured of an operation and its reference.
/// </summary>
/// <param name="OperationNanoseconds">
/// The time one call of the operation took in its fastest sample, in nanoseconds.
/// </param>
/// <param name="ReferenceNanoseconds">
/// The time one call of the reference took in its fastest sample, in nanoseconds.
/// </param>
/// <param name="AllocatedBytes">The bytes one call of the operation allocated on its own thread.</param>
public readonly record struct PerformanceMeasurement(
    double OperationNanoseconds,
    double ReferenceNanoseconds,
    long AllocatedBytes)
{
    /// <summary>
    /// Gets the number of times as long as the reference the operation took.
    /// </summary>
    /// <value>The quotient of the two times.</value>
    public double Ratio =>
        OperationNanoseconds / ReferenceNanoseconds;

    /// <summary>
    /// Returns the measurement as text, for a test's output.
    /// </summary>
    /// <returns>The ratio, both times in microseconds, and the bytes allocated.</returns>
    public override string ToString() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{Ratio:F2} times its reference ({OperationNanoseconds / 1_000:F2} us against {ReferenceNanoseconds / 1_000:F2} us), {AllocatedBytes} bytes");
}
