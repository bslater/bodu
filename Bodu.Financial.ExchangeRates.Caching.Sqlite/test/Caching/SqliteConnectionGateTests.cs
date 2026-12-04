// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteConnectionGateTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Caching;

/// <summary>
/// Verifies that <see cref="SqliteConnectionGate" /> serializes the opens, closes, and pool clears of the connections
/// that share a connection string.
/// </summary>
[TestClass]
public sealed partial class SqliteConnectionGateTests
{
    /// <summary>
    /// How long a test holds a connection string's lock while it checks that an action waits for the lock.
    /// </summary>
    private static readonly TimeSpan HeldLockInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long a test waits for a thread to start, or for an action to finish once the lock is released.
    /// </summary>
    private static readonly TimeSpan CompletionTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs an action on another thread while holding the lock for a connection string, and asserts that the action
    /// waits until the lock is released and then completes without throwing.
    /// </summary>
    /// <param name="connectionString">The connection string whose lock is held.</param>
    /// <param name="action">The action expected to take the lock.</param>
    /// <remarks>
    /// The action runs on a dedicated thread rather than a task, because a task that waits could run inline on the
    /// holding thread, whose lock is reentrant.
    /// </remarks>
    internal static void AssertWaitsForLock(string connectionString, Action action)
    {
        using var started = new ManualResetEventSlim();
        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                started.Set();
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        {
            IsBackground = true,
        };

        lock (SqliteConnectionGate.LockFor(connectionString))
        {
            worker.Start();
            Assert.IsTrue(started.Wait(CompletionTimeout), "the worker thread starts");
            Assert.IsFalse(worker.Join(HeldLockInterval), "the action waits while the connection string's lock is held");
        }

        Assert.IsTrue(worker.Join(CompletionTimeout), "the action completes once the lock is released");
        Assert.IsNull(failure, $"the action does not throw: {failure}");
    }

    /// <summary>
    /// Builds the connection string of a new, uniquely named shared in-memory database.
    /// </summary>
    /// <returns>A connection string that no other test uses.</returns>
    private static string NewConnectionString() =>
        $"Data Source=gate-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
}
