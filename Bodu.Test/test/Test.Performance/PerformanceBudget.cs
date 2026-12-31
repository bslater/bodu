// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceBudget.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Kat;

namespace Bodu.Test.Performance;

/// <summary>
/// Represents the time and memory one operation of a library may take, as a row of a performance test.
/// </summary>
/// <param name="Name">The short label that identifies the operation in test output.</param>
/// <param name="Operation">The operation, which does the same work on every call.</param>
/// <param name="Reference">
/// The operation it is timed against on the same machine, in the same run: work of the same kind that a change to the
/// library does not touch, such as <see cref="JsonReference{T}" />'s for a text format.
/// </param>
/// <param name="MaximumRatio">
/// The most times as long as <paramref name="Reference" /> that <paramref name="Operation" /> may take.
/// </param>
/// <param name="MaximumAllocatedBytes">The most bytes one call may allocate on its own thread.</param>
/// <remarks>
/// <para>
/// A time in microseconds would hold only for the machine it was measured on, so the limit is a ratio: a slow or busy
/// machine slows both operations. The bytes a call allocates depend on neither.
/// </para>
/// <para>
/// Set <paramref name="MaximumRatio" /> to about one and a half times the largest ratio measured on any supported
/// runtime. That is wide enough for the differences between processors, and narrow enough to fail on work done twice.
/// A smaller slowdown needs the library's benchmarks. Raise a limit only for a slowdown that is meant, and lower it
/// when the operation becomes faster, so that the gain is kept.
/// </para>
/// </remarks>
public sealed record PerformanceBudget(
    string Name,
    Action Operation,
    Action Reference,
    double MaximumRatio,
    long MaximumAllocatedBytes) : IKat;
