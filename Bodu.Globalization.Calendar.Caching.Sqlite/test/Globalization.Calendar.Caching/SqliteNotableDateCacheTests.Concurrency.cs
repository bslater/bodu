// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteNotableDateCacheTests.Concurrency.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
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
    /// The directory the pool-growth stress test creates its databases in.
    /// </summary>
    private static readonly string PoolGrowthDirectory = Path.Combine(Path.GetTempPath(), "bodu-notable-dates-sqlite-tests");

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
        Directory.CreateDirectory(PoolGrowthDirectory);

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
        string path = Path.Combine(PoolGrowthDirectory, $"{Guid.NewGuid():N}.db");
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
}
