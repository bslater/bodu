// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteRateCacheTests.Concurrency.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using Bodu.Caching;
using Bodu.Financial.Currencies;
using Microsoft.Data.Sqlite;

namespace Bodu.Financial.ExchangeRates.Caching.Sqlite;

/// <summary>
/// Verifies the connection-level concurrency settings applied by <see cref="SqliteRateCache" /> on open - the
/// write-ahead logging mode that lets caches and processes share one file safely.
/// </summary>
public sealed partial class SqliteRateCacheTests
{
    /// <summary>
    /// Verifies that a file-backed cache with write-ahead logging enabled switches the database file to WAL journal
    /// mode, which a separate connection observes from the persisted file header.
    /// </summary>
    [TestMethod]
    public void Constructor_WhenWriteAheadLoggingEnabled_ShouldSetFileJournalModeToWal()
    {
        string path = NewDatabasePath();
        var cache = new SqliteRateCache(new SqliteRateCacheOptions
        {
            Provider = Provider,
            DatabaseFilePath = path,
            UseWriteAheadLogging = true,
        });
        _caches.Add(cache);

        Assert.AreEqual("wal", ReadJournalMode(path));
    }

    /// <summary>
    /// Verifies that a file-backed cache with write-ahead logging disabled leaves the database in its default
    /// (non-WAL) journal mode.
    /// </summary>
    [TestMethod]
    public void Constructor_WhenWriteAheadLoggingDisabled_ShouldLeaveFileJournalModeNonWal()
    {
        string path = NewDatabasePath();
        var cache = new SqliteRateCache(new SqliteRateCacheOptions
        {
            Provider = Provider,
            DatabaseFilePath = path,
            UseWriteAheadLogging = false,
        });
        _caches.Add(cache);

        Assert.AreNotEqual("wal", ReadJournalMode(path));
    }

    /// <summary>
    /// Verifies that enabling write-ahead logging over a shared in-memory database - which cannot honor WAL - is applied
    /// best-effort: construction does not throw, the database stays in its native <c>memory</c> journal mode, and rates
    /// still round-trip.
    /// </summary>
    [TestMethod]
    public void Constructor_WhenSharedInMemoryDatabaseWithWal_ShouldNotThrowAndLeaveMemoryJournalMode()
    {
        string connectionString = $"Data Source=bodu-test-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        var cache = new SqliteRateCache(new SqliteRateCacheOptions
        {
            Provider = Provider,
            ConnectionString = connectionString,
            UseWriteAheadLogging = true,
        });
        _caches.Add(cache);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        cache.Store(Pair, new[] { new CachedRate(new DateOnly(2023, 1, 3), 0.5000m, now) }, Duration, now);

        // A second connection to the same shared in-memory database observes its journal mode.
        using var probe = new SqliteConnection(connectionString);
        probe.Open();
        using SqliteCommand command = probe.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";
        string mode = ((string)command.ExecuteScalar()!).ToLowerInvariant();

        Assert.AreEqual("memory", mode, "an in-memory database keeps its native journal mode rather than switching to WAL");
        Assert.HasCount(1, cache.GetRates(Pair, Duration, now), "the rate still round-trips through the WAL-requested in-memory cache");
    }

    /// <summary>
    /// Verifies that a non-default busy timeout is accepted and the cache still stores and serves rates, exercising the
    /// <c>busy_timeout</c> pragma path with a configured value.
    /// </summary>
    [TestMethod]
    public void Store_WhenCustomBusyTimeoutConfigured_ShouldStoreAndRead()
    {
        string path = NewDatabasePath();
        var cache = new SqliteRateCache(new SqliteRateCacheOptions
        {
            Provider = Provider,
            DatabaseFilePath = path,
            BusyTimeout = TimeSpan.FromSeconds(1),
        });
        _caches.Add(cache);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        cache.Store(Pair, new[] { new CachedRate(new DateOnly(2023, 1, 3), 0.5000m, now) }, Duration, now);

        Assert.HasCount(1, cache.GetRates(Pair, Duration, now));
    }

    /// <summary>
    /// Verifies that a zero busy timeout - which disables waiting on a held lock - still allows an uncontended store and
    /// read to succeed.
    /// </summary>
    [TestMethod]
    public void Store_WhenBusyTimeoutIsZero_ShouldStoreAndRead()
    {
        string path = NewDatabasePath();
        var cache = new SqliteRateCache(new SqliteRateCacheOptions
        {
            Provider = Provider,
            DatabaseFilePath = path,
            BusyTimeout = TimeSpan.Zero,
        });
        _caches.Add(cache);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        cache.Store(Pair, new[] { new CachedRate(new DateOnly(2023, 1, 3), 0.5000m, now) }, Duration, now);

        Assert.HasCount(1, cache.GetRates(Pair, Duration, now));
    }

    /// <summary>
    /// Verifies that a single shared cache instance - the way it is registered in DI - handles concurrent writes to
    /// different pairs without losing any: every pair written in parallel reads back its own rate, exercising the
    /// per-pair lock granularity and the per-operation connections under contention.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public async Task Store_WhenManyThreadsWriteDifferentPairsOnOneInstance_ShouldPersistEvery()
    {
        SqliteRateCache cache = CreateFileCache();
        var date = new DateOnly(2023, 1, 3);
        DateTimeOffset now = DateTimeOffset.UtcNow;

        CurrencyPair[] pairs =
        {
            new(CurrencyCode.AUD, CurrencyCode.USD),
            new(CurrencyCode.GBP, CurrencyCode.USD),
            new(CurrencyCode.EUR, CurrencyCode.USD),
            new(CurrencyCode.JPY, CurrencyCode.USD),
            new(CurrencyCode.CAD, CurrencyCode.USD),
            new(CurrencyCode.CHF, CurrencyCode.USD),
            new(CurrencyCode.NZD, CurrencyCode.USD),
            new(CurrencyCode.SGD, CurrencyCode.USD),
        };

        // Each pair is written from its own task concurrently against the one shared instance.
        List<Task> writes = new();
        for (int i = 0; i < pairs.Length; i++)
        {
            CurrencyPair pair = pairs[i];
            decimal rate = 0.5000m + (0.0100m * i);
            writes.Add(Task.Run(() => cache.Store(pair, new[] { new CachedRate(date, rate, now) }, Duration, now)));
        }

        await Task.WhenAll(writes);

        // Every pair must have persisted its own rate; none lost to lock contention or a swallowed busy failure.
        for (int i = 0; i < pairs.Length; i++)
        {
            IReadOnlyList<CachedRate> rows = cache.GetRates(pairs[i], Duration, now);

            Assert.HasCount(1, rows, $"pair {pairs[i].From}{pairs[i].To} persisted its row");
            Assert.AreEqual(0.5000m + (0.0100m * i), rows[0].Rate, $"pair {pairs[i].From}{pairs[i].To} kept its own rate");
        }
    }

    /// <summary>
    /// Verifies that concurrent stores of different pairs persist every pair across thousands of fresh caches written
    /// eight at a time, each store opening a pooled connection while its cache's pool is still growing. During that
    /// growth the Microsoft.Data.Sqlite pool can hand one native connection to two stores and lose the second store's
    /// write (#1413); the single-cache test above meets that race about once in several hundred runs, so this one gives
    /// it tens of thousands of chances and stops at the first lost write.
    /// </summary>
    [TestMethod]
    [TestCategory("Stress")]
    public void Store_WhenConcurrentWritesGrowManyFreshConnectionPools_ShouldPersistEveryPair()
    {
        // Eight lanes each write to a new cache over a new database, round after round, so eight pools grow at once. The
        // writers spend most of a round in SQLite's busy back-off, which leaves the processors free for the other lanes.
        const int Lanes = 8;
        const int RoundsPerLane = 2500;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var logger = new CapturingLogger();
        ConcurrentQueue<string> lostWrites = new();
        ConcurrentQueue<Exception> errors = new();
        Directory.CreateDirectory(PoolGrowthDirectory);

        var lanes = new Thread[Lanes];
        for (int index = 0; index < Lanes; index++)
        {
            int lane = index;
            lanes[index] = new Thread(() =>
            {
                for (int round = 0; round < RoundsPerLane && lostWrites.IsEmpty && errors.IsEmpty; round++)
                {
                    try
                    {
                        StoreEveryPairInFreshCache($"lane {lane}, round {round}", now, logger, lostWrites, errors);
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
            lostWrites,
            $"every pair persists its write; lost: {string.Join(", ", lostWrites.Take(5))}; swallowed: "
            + string.Join("; ", logger.Entries.Take(3).Select(entry => entry.Exception?.Message ?? entry.Message)));
    }

    /// <summary>
    /// Verifies that many concurrent same-pair range writes against a single shared cache instance leave the pair's
    /// state internally consistent: the per-pair lock serializes them so exactly one merged row survives with its
    /// coverage window, never a torn or duplicated set.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public async Task StoreFetchedRange_WhenManyThreadsWriteSamePairOnOneInstance_ShouldKeepStateConsistent()
    {
        SqliteRateCache cache = CreateFileCache();
        var date = new DateOnly(2023, 1, 3);
        DateTimeOffset now = DateTimeOffset.UtcNow;

        List<Task> writes = new();
        for (int i = 0; i < 64; i++)
        {
            decimal rate = (i % 2 == 0) ? 0.5000m : 0.6000m;
            writes.Add(Task.Run(() => cache.StoreFetchedRange(
                Pair, new[] { new CachedRate(date, rate, now) }, date, date, Duration, now)));
        }

        await Task.WhenAll(writes);

        IReadOnlyList<CachedRate> rows = cache.GetRates(Pair, Duration, now);
        DateRangeCoverage coverage = cache.GetCoverage(Pair, Duration, now);

        Assert.HasCount(1, rows, "exactly one merged row survives, never a torn or duplicated set");
        Assert.IsTrue(rows[0].Rate == 0.5000m || rows[0].Rate == 0.6000m, "the surviving rate is one writer's, not a mix");
        Assert.IsTrue(coverage.Contains(date, date), "coverage is present with its row");
    }

    /// <summary>
    /// Verifies that reads running concurrently with writes against a single shared instance never throw and always
    /// observe a consistent value: each read returns either no row or a row carrying one of the written rates, which the
    /// write-ahead logging mode allows without blocking the writer.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public async Task GetRates_WhenReadConcurrentlyWithWrites_ShouldNeverThrowAndStayConsistent()
    {
        SqliteRateCache cache = CreateFileCache();
        var date = new DateOnly(2023, 1, 3);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        decimal[] rates = { 0.5000m, 0.6000m, 0.7000m };

        ConcurrentBag<Exception> errors = new();
        ConcurrentBag<decimal> observed = new();

        List<Task> work = new();
        for (int i = 0; i < 32; i++)
        {
            decimal rate = rates[i % rates.Length];
            work.Add(Task.Run(() =>
            {
                try
                {
                    cache.Store(Pair, new[] { new CachedRate(date, rate, now) }, Duration, now);
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }));
            work.Add(Task.Run(() =>
            {
                try
                {
                    IReadOnlyList<CachedRate> rows = cache.GetRates(Pair, Duration, now);
                    if (rows.Count > 0)
                        observed.Add(rows[0].Rate);
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }));
        }

        await Task.WhenAll(work);

        Assert.IsEmpty(errors, "neither concurrent reads nor writes surface an exception");
        foreach (decimal rate in observed)
            Assert.Contains(rate, rates, "a concurrent read only ever observes a written rate, never a torn value");
    }

    /// <summary>
    /// Verifies that constructing a cache opens its keep-alive connection under the lock of its connection string, so
    /// that the construction waits while another thread holds that lock and then completes.
    /// </summary>
    [TestMethod]
    public void Constructor_WhenConnectionStringLockIsHeld_ShouldWaitToOpenTheKeepAliveConnection()
    {
        var options = new SqliteRateCacheOptions { Provider = Provider, DatabaseFilePath = NewDatabasePath() };
        SqliteRateCache? cache = null;

        SqliteConnectionGateTests.AssertWaitsForLock(options.ResolveConnectionString(), () =>
        {
            cache = new SqliteRateCache(options);
        });

        Assert.IsNotNull(cache);
        _caches.Add(cache);
        Assert.IsEmpty(cache.GetRates(Pair, Duration, DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Verifies that a store opens its connection under the lock of the cache's connection string, so that the store
    /// waits while another thread holds that lock and then persists its rate.
    /// </summary>
    [TestMethod]
    public void Store_WhenConnectionStringLockIsHeld_ShouldWaitToOpenItsConnection()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        string path = NewDatabasePath();
        SqliteRateCache cache = CreateFileCache(path);

        SqliteConnectionGateTests.AssertWaitsForLock(ConnectionStringOf(path), () =>
        {
            cache.Store(Pair, new[] { new CachedRate(PoolGrowthDate, 0.5000m, now) }, Duration, now);
        });

        IReadOnlyList<CachedRate> rows = cache.GetRates(Pair, Duration, now);
        Assert.HasCount(1, rows);
        Assert.AreEqual(0.5000m, rows[0].Rate);
    }

    /// <summary>
    /// Verifies that disposing a cache closes its keep-alive connection and clears the pool under the lock of its
    /// connection string, so that the disposal waits while another thread holds that lock.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenConnectionStringLockIsHeld_ShouldWaitToReleaseItsConnections()
    {
        string path = NewDatabasePath();
        SqliteRateCache cache = CreateFileCache(path);

        SqliteConnectionGateTests.AssertWaitsForLock(ConnectionStringOf(path), cache.Dispose);
    }

    /// <summary>
    /// The currency pairs the pool-growth stress test writes concurrently to each fresh cache.
    /// </summary>
    private static readonly CurrencyPair[] PoolGrowthPairs =
    {
        new(CurrencyCode.AUD, CurrencyCode.USD),
        new(CurrencyCode.GBP, CurrencyCode.USD),
        new(CurrencyCode.EUR, CurrencyCode.USD),
        new(CurrencyCode.JPY, CurrencyCode.USD),
        new(CurrencyCode.CAD, CurrencyCode.USD),
        new(CurrencyCode.CHF, CurrencyCode.USD),
        new(CurrencyCode.NZD, CurrencyCode.USD),
        new(CurrencyCode.SGD, CurrencyCode.USD),
    };

    /// <summary>
    /// The observation date of every rate the pool-growth stress test writes.
    /// </summary>
    private static readonly DateOnly PoolGrowthDate = new(2023, 1, 3);

    /// <summary>
    /// The directory the pool-growth stress test creates its databases in.
    /// </summary>
    private static readonly string PoolGrowthDirectory = Path.Combine(Path.GetTempPath(), "bodu-exchange-rates-sqlite-tests");

    /// <summary>
    /// Returns the rate the pool-growth stress test writes for the pair at an index, distinct for every pair.
    /// </summary>
    /// <param name="index">The index of the pair in <see cref="PoolGrowthPairs" />.</param>
    /// <returns>The rate written for the pair.</returns>
    private static decimal PoolGrowthRate(int index) =>
        0.5000m + (0.0100m * index);

    /// <summary>
    /// Returns the connection string that a cache over a database file opens its connections with.
    /// </summary>
    /// <param name="path">The database file path.</param>
    /// <returns>The connection string the cache resolves for <paramref name="path" />.</returns>
    private static string ConnectionStringOf(string path) =>
        new SqliteRateCacheOptions { Provider = Provider, DatabaseFilePath = path }.ResolveConnectionString();

    /// <summary>
    /// Writes every pool-growth pair to a new cache over a new database file, each pair from its own thread at once,
    /// then records each pair whose rate did not persist and deletes the database.
    /// </summary>
    /// <param name="round">The lane and round the writes belong to, named in a failure message.</param>
    /// <param name="now">The instant the rates are stored and read at.</param>
    /// <param name="logger">The logger each cache reports a swallowed storage failure to.</param>
    /// <param name="lostWrites">Receives a description of each pair whose rate did not persist.</param>
    /// <param name="errors">Receives each exception a store throws.</param>
    private static void StoreEveryPairInFreshCache(
        string round,
        DateTimeOffset now,
        CapturingLogger logger,
        ConcurrentQueue<string> lostWrites,
        ConcurrentQueue<Exception> errors)
    {
        string path = Path.Combine(PoolGrowthDirectory, $"{Guid.NewGuid():N}.db");
        try
        {
            // A generous busy timeout keeps a writer waiting on the database lock from failing, so that only the
            // pool can lose a write.
            using var cache = new SqliteRateCache(
                new SqliteRateCacheOptions { Provider = Provider, DatabaseFilePath = path, BusyTimeout = TimeSpan.FromSeconds(30) },
                logger: logger);

            var writers = new Thread[PoolGrowthPairs.Length];
            for (int i = 0; i < PoolGrowthPairs.Length; i++)
            {
                CurrencyPair pair = PoolGrowthPairs[i];
                CachedRate[] rates = { new(PoolGrowthDate, PoolGrowthRate(i), now) };
                writers[i] = new Thread(() =>
                {
                    try
                    {
                        cache.Store(pair, rates, Duration, now);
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

            for (int i = 0; i < PoolGrowthPairs.Length; i++)
            {
                IReadOnlyList<CachedRate> rows = cache.GetRates(PoolGrowthPairs[i], Duration, now);
                if (rows.Count != 1 || rows[0].Rate != PoolGrowthRate(i))
                    lostWrites.Enqueue($"{PoolGrowthPairs[i].From}{PoolGrowthPairs[i].To} in {round}");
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
    /// Reads the persisted journal mode of the database file through an independent connection.
    /// </summary>
    /// <param name="path">The database file path to inspect.</param>
    /// <returns>The lower-case journal-mode name reported by the database.</returns>
    private static string ReadJournalMode(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";

        return ((string)command.ExecuteScalar()!).ToLowerInvariant();
    }
}
