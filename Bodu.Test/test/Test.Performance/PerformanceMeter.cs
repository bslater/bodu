// ---------------------------------------------------------------------------------------------------------------
// <copyright file="PerformanceMeter.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Diagnostics;

namespace Bodu.Test.Performance;

/// <summary>
/// Times an operation against a reference, and counts the bytes it allocates.
/// </summary>
/// <remarks>
/// Both operations are first run until the runtime has compiled them with full optimization, which shows as times that
/// have stopped improving. They are then sampled in turn, so that whatever else the machine is doing falls on both, and
/// the fastest sample of each is kept, because another process can only make a sample slower. A measurement takes a
/// second or two.
/// </remarks>
public static class PerformanceMeter
{
    /// <summary>The least number of warm-up rounds, more than the four in which a method called often goes through every compilation tier.</summary>
    private const int MinimumWarmUpRounds = 6;

    /// <summary>The most warm-up rounds, for a machine too busy for its times to settle.</summary>
    private const int MaximumWarmUpRounds = 24;

    /// <summary>The number of rounds in a row that must bring no improvement for the warm-up to end.</summary>
    private const int SettledRounds = 3;

    /// <summary>The part of its fastest time a round must fall below to count as an improvement.</summary>
    private const double Improvement = 0.95;

    /// <summary>The number of calls of a warm-up round, which is more than the 30 after which the runtime recompiles a method.</summary>
    private const int WarmUpCalls = 40;

    /// <summary>The number of samples taken of each operation.</summary>
    private const int Samples = 60;

    /// <summary>The number of calls counted to find what one allocates, the least of which holds none of the runtime's own.</summary>
    private const int AllocationCalls = 8;

    /// <summary>The pause of a warm-up round, longer than the 100 ms the runtime waits before it recompiles methods in the background.</summary>
    private static readonly TimeSpan s_warmUpPause = TimeSpan.FromMilliseconds(110);

    /// <summary>The time a sample takes at least.</summary>
    private static readonly TimeSpan s_sampleTime = TimeSpan.FromMilliseconds(2);

    /// <summary>
    /// Measures an operation against a reference.
    /// </summary>
    /// <param name="operation">The operation, which does the same work on every call.</param>
    /// <param name="reference">The operation it is timed against.</param>
    /// <returns>The time each takes, and the bytes the operation allocates.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="operation" /> or <paramref name="reference" /> is <see langword="null" />.
    /// </exception>
    public static PerformanceMeasurement Measure(Action operation, Action reference)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(reference);

        WarmUp(operation, reference);

        int operationCalls = CountCalls(operation);
        int referenceCalls = CountCalls(reference);
        double operationTime = double.MaxValue;
        double referenceTime = double.MaxValue;
        for (int sample = 0; sample < Samples; sample++)
        {
            operationTime = Math.Min(operationTime, TimeCalls(operation, operationCalls));
            referenceTime = Math.Min(referenceTime, TimeCalls(reference, referenceCalls));
        }

        return new PerformanceMeasurement(operationTime, referenceTime, MeasureAllocation(operation));
    }

    /// <summary>
    /// Counts the bytes one call of an operation allocates on the calling thread, once it has been called before.
    /// </summary>
    /// <param name="operation">The operation, which allocates the same on every call.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation" /> is <see langword="null" />.</exception>
    public static long MeasureAllocation(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        operation();
        long least = long.MaxValue;
        for (int call = 0; call < AllocationCalls; call++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            operation();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return least;
    }

    /// <summary>
    /// Runs both operations in rounds, with a pause after each in which the runtime recompiles them, until neither has
    /// become faster for a few rounds.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <param name="reference">Its reference.</param>
    private static void WarmUp(Action operation, Action reference)
    {
        double operationTime = double.MaxValue;
        double referenceTime = double.MaxValue;
        int settled = 0;
        for (int round = 0; round < MaximumWarmUpRounds && (round < MinimumWarmUpRounds || settled < SettledRounds); round++)
        {
            double operationRound = TimeCalls(operation, WarmUpCalls);
            double referenceRound = TimeCalls(reference, WarmUpCalls);
            bool improved = operationRound < operationTime * Improvement || referenceRound < referenceTime * Improvement;
            settled = improved ? 0 : settled + 1;
            operationTime = Math.Min(operationTime, operationRound);
            referenceTime = Math.Min(referenceTime, referenceRound);
            Thread.Sleep(s_warmUpPause);
        }
    }

    /// <summary>
    /// Counts the calls of an operation that fill a sample.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <returns>The number of calls, at least one.</returns>
    private static int CountCalls(Action action)
    {
        int calls = 0;
        long start = Stopwatch.GetTimestamp();
        while (calls == 0 || Stopwatch.GetElapsedTime(start) < s_sampleTime)
        {
            action();
            calls++;
        }

        return calls;
    }

    /// <summary>
    /// Times a number of calls of an operation.
    /// </summary>
    /// <param name="action">The operation.</param>
    /// <param name="calls">The number of calls.</param>
    /// <returns>The time one call took, in nanoseconds.</returns>
    private static double TimeCalls(Action action, int calls)
    {
        long start = Stopwatch.GetTimestamp();
        for (int call = 0; call < calls; call++)
            action();

        return Stopwatch.GetElapsedTime(start).TotalNanoseconds / calls;
    }
}
