// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteNotableDateCacheTests.Concurrency.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using Bodu.Caching;
using Bodu.Test;
using Bodu.Test.Logging;
using Microsoft.Data.Sqlite;

namespace Bodu.Globalization.Calendar.Caching;

/// <summary>
/// Verifies that <see cref="SqliteNotableDateCache" /> keeps every write made concurrently through its per-operation
/// pooled connections.
/// </summary>
public sealed partial class SqliteNotableDateCacheTests
{
    /// <summary>
    /// The territories the pool-growth stress test stores concurrently in each fresh cache.
    /// </summary>
    private static readonly string[] PoolGrowthTerritories = { "US", "GB", "DE", "FR", "JP", "AU", "CA", "NZ" };

    /// <summary>
    /// The directory the concurrency tests create their databases in.
    /// </summary>
    private static readonly string DatabaseDirectory = Path.Combine(Path.GetTempPath(), "bodu-notable-dates-sqlite-tests");

    /// <summary>
    /// The freshness window the pool-growth stress test stores and reads its years with.
    /// </summary>
    private static readonly TimeSpan PoolGrowthTtl = TimeSpan.FromDays(30);

    /// <summary>
    /// Verifies that concurrent stores of different territories store every territory across thousands of fresh caches
    /// written eight at a time, each store opening pooled connections while its cache's pool is still growing. During
    /// that growth the Microsoft.Data.Sqlite pool can hand one native connection to two stores and fail the second
    /// store's write (#1413), so the test gives that race tens of thousands of chances and stops at the first failure.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Stress)]
    public void StoreYear_WhenConcurrentWritesGrowManyFreshConnectionPools_ShouldStoreEveryTerritory()
    {
        // Eight lanes each write to a new cache over a new database, round after round, so eight pools grow at once. The
        // writers spend most of a round in SQLite's busy back-off, which leaves the processors free for the other lanes.
        const int Lanes = 8;
        const int RoundsPerLane = 2500;

        var logger = new CapturingLogger();
        ConcurrentQueue<string> failedWrites = new();
        ConcurrentQueue<Exception> errors = new();
        Directory.CreateDirectory(DatabaseDirectory);

        var lanes = new Thread[Lanes];
        for (int index = 0; index < Lanes; index++)
        {
            int lane = index;
            lanes[index] = new Thread(() =>
            {
                for (int round = 0; round < RoundsPerLane && failedWrites.IsEmpty && errors.IsEmpty; round++)
                {
                    try
                    {
                        StoreEveryTerritoryInFreshCache($"lane {lane}, round {round}", logger, failedWrites, errors);
                    }
                    catch (Exception ex)
                    {
                        errors.Enqueue(ex);
                    }
                }
            });
        }

        foreach (Thread thread in lanes)
            thread.Start();

        foreach (Thread thread in lanes)
            thread.Join();

        Assert.IsEmpty(errors, $"no store or read throws: {string.Join("; ", errors.Take(3))}");
        Assert.IsEmpty(
            failedWrites,
            $"every territory stores its year; failed: {string.Join(", ", failedWrites.Take(5))}; swallowed: "
            + string.Join("; ", logger.Entries.Take(3).Select(entry => entry.Exception?.Message ?? entry.Message)));
    }

    /// <summary>
    /// Verifies that constructing a cache opens its keep-alive connection under the lock of its connection string, so
    /// that the construction waits while another thread holds that lock and then completes.
    /// </summary>
    [TestMethod]
    public void Constructor_WhenConnectionStringLockIsHeld_ShouldWaitToOpenTheKeepAliveConnection()
    {
        string path = NewDatabasePath();
        var options = new SqliteNotableDateCacheOptions { DatabaseFilePath = path };
        SqliteNotableDateCache? cache = null;
        try
        {
            AssertWaitsForLock(options.ResolveConnectionString(), () =>
            {
                cache = new SqliteNotableDateCache(options);
            });

            Assert.IsNotNull(cache);
            Assert.IsNull(cache.GetYear("US", 2026, "v1", PoolGrowthTtl, Now));
        }
        finally
        {
            cache?.Dispose();
            DeleteDatabase(path);
        }
    }

    /// <summary>
    /// Verifies that storing a year opens its connections under the lock of the cache's connection string, so that the
    /// store waits while another thread holds that lock and then stores the year.
    /// </summary>
    [TestMethod]
    public void StoreYear_WhenConnectionStringLockIsHeld_ShouldWaitToOpenItsConnection()
    {
        string path = NewDatabasePath();
        try
        {
            using var cache = new SqliteNotableDateCache(path);
            var entry = new NotableDateCacheEntry("US", 2026, "v1", new[] { NotableDateCacheTestFactory.ObservedHoliday(2026) }, Now);
            NotableDateCacheWriteStatus status = NotableDateCacheWriteStatus.Failed;

            AssertWaitsForLock(ConnectionStringOf(path), () =>
            {
                status = cache.StoreYear(entry, PoolGrowthTtl, Now);
            });

            Assert.AreEqual(NotableDateCacheWriteStatus.Stored, status);
            Assert.IsNotNull(cache.GetYear("US", 2026, "v1", PoolGrowthTtl, Now));
        }
        finally
        {
            DeleteDatabase(path);
        }
    }

    /// <summary>
    /// Verifies that disposing a cache closes its keep-alive connection and clears the pool under the lock of its
    /// connection string, so that the disposal waits while another thread holds that lock.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenConnectionStringLockIsHeld_ShouldWaitToReleaseItsConnections()
    {
        string path = NewDatabasePath();
        try
        {
            var cache = new SqliteNotableDateCache(path);

            AssertWaitsForLock(ConnectionStringOf(path), cache.Dispose);
        }
        finally
        {
            DeleteDatabase(path);
        }
    }

    /// <summary>
    /// Stores a year for every pool-growth territory in a new cache over a new database file, each territory from its
    /// own thread at once, then records each territory whose year was not stored and deletes the database.
    /// </summary>
    /// <param name="round">The lane and round the writes belong to, named in a failure message.</param>
    /// <param name="logger">The logger each cache reports a swallowed storage failure to.</param>
    /// <param name="failedWrites">Receives a description of each territory whose year was not stored.</param>
    /// <param name="errors">Receives each exception a store throws.</param>
    private static void StoreEveryTerritoryInFreshCache(
        string round,
        CapturingLogger logger,
        ConcurrentQueue<string> failedWrites,
        ConcurrentQueue<Exception> errors)
    {
        string path = Path.Combine(DatabaseDirectory, $"{Guid.NewGuid():N}.db");
        try
        {
            // A generous busy timeout keeps a writer waiting on the database lock from failing, so that only the
            // pool can fail a write.
            using var cache = new SqliteNotableDateCache(
                new SqliteNotableDateCacheOptions { DatabaseFilePath = path, BusyTimeout = TimeSpan.FromSeconds(30) },
                logger: logger);

            var writers = new Thread[PoolGrowthTerritories.Length];
            for (int i = 0; i < PoolGrowthTerritories.Length; i++)
            {
                var entry = new NotableDateCacheEntry(
                    PoolGrowthTerritories[i], 2026, "v1", new[] { NotableDateCacheTestFactory.ObservedHoliday(2026) }, Now);
                writers[i] = new Thread(() =>
                {
                    try
                    {
                        NotableDateCacheWriteStatus status = cache.StoreYear(entry, PoolGrowthTtl, Now);
                        if (status != NotableDateCacheWriteStatus.Stored)
                            failedWrites.Enqueue($"{entry.Territory} reported {status} in {round}");
                    }
                    catch (Exception ex)
                    {
                        errors.Enqueue(ex);
                    }
                });
            }

            foreach (Thread writer in writers)
                writer.Start();

            foreach (Thread writer in writers)
                writer.Join();

            foreach (string territory in PoolGrowthTerritories)
            {
                if (cache.GetYear(territory, 2026, "v1", PoolGrowthTtl, Now) is null)
                    failedWrites.Enqueue($"{territory} read back nothing in {round}");
            }
        }
        finally
        {
            DeleteDatabase(path);
        }
    }

    /// <summary>
    /// Closes the idle pooled connections to a database file, then deletes it and its write-ahead logging files.
    /// </summary>
    /// <param name="path">The database file to delete.</param>
    /// <remarks>
    /// The pool keeps a disposed cache's connections open, and Windows does not delete an open file, so the pool is
    /// cleared first.
    /// </remarks>
    private static void DeleteDatabase(string path)
    {
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString()))
            SqliteConnection.ClearPool(connection);

        foreach (string file in new[] { path, path + "-wal", path + "-shm" })
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Best-effort cleanup.
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort cleanup.
            }
        }
    }

    /// <summary>
    /// Builds a unique database file path in the directory the concurrency tests create their databases in.
    /// </summary>
    /// <returns>A database file path that no other test uses.</returns>
    private static string NewDatabasePath()
    {
        Directory.CreateDirectory(DatabaseDirectory);
        return Path.Combine(DatabaseDirectory, $"{Guid.NewGuid():N}.db");
    }

    /// <summary>
    /// Returns the connection string that a cache over a database file opens its connections with.
    /// </summary>
    /// <param name="path">The database file path.</param>
    /// <returns>The connection string the cache resolves for <paramref name="path" />.</returns>
    private static string ConnectionStringOf(string path) =>
        new SqliteNotableDateCacheOptions { DatabaseFilePath = path }.ResolveConnectionString();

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
    private static void AssertWaitsForLock(string connectionString, Action action)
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
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(30)), "the worker thread starts");
            Assert.IsFalse(worker.Join(TimeSpan.FromMilliseconds(250)), "the action waits while the connection string's lock is held");
        }

        Assert.IsTrue(worker.Join(TimeSpan.FromSeconds(30)), "the action completes once the lock is released");
        Assert.IsNull(failure, $"the action does not throw: {failure}");
    }
}
