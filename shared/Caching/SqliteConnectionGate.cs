// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteConnectionGate.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Microsoft.Data.Sqlite;

namespace Bodu.Caching;

/// <summary>
/// Creates the pooled SQLite connections a cache opens, and clears their pool, holding one lock per connection string
/// across every open, close, and clear, so that the Microsoft.Data.Sqlite connection pool cannot lease one native
/// connection to two callers.
/// </summary>
/// <remarks>
/// <para>
/// The Microsoft.Data.Sqlite pool scans for leaked connections, ones marked active that no
/// <see cref="SqliteConnection" /> holds any longer, when it is cleared and when a caller opens a connection and finds
/// no idle one pooled, and it reclaims each one it finds. A close detaches the <see cref="SqliteConnection" /> before
/// it marks the connection inactive, and up to version 10.0.12 an open marks the connection active before it attaches
/// the <see cref="SqliteConnection" />, so between those two steps the connection looks leaked. The 8.0 pool locks
/// neither step against the scan, and the 10.0 pool locks only the close. A scan that runs between the two steps
/// reclaims a connection that is still being opened or returned, after which the pool can lease the one native
/// connection to two callers at once: their statements interleave and fail, typically with "cannot start a transaction
/// within a transaction", and a scan made by a clear disposes the connection under its caller. Version 10.0.13 attaches
/// the <see cref="SqliteConnection" /> first, which closes the 10.0 pool's last window; no 8.0 release does.
/// </para>
/// <para>
/// Every connection this type creates holds its connection string's lock in <see cref="SqliteConnection.Open" /> and
/// <see cref="SqliteConnection.Close" />, and <see cref="ClearPool" /> holds it too, so a leak scan that one of these
/// operations starts cannot find another of them between its two steps. Connections opened with equal connection
/// strings always share a lock; different connection strings may share one too, which only serializes their opens and
/// closes. The lock covers only the connections of the assembly this type is compiled into: another assembly, or
/// application code, that opens the same connection string is not serialized with them, nor is the pool's own
/// background pruning.
/// </para>
/// <para>
/// This type is a shared cache-infrastructure primitive: it is linked as source into each SQLite cache package
/// (namespace <c>Bodu.Caching</c>) and compiled <see langword="internal" /> per assembly.
/// </para>
/// </remarks>
internal static class SqliteConnectionGate
{
    /// <summary>The number of locks the connection strings are spread across, a power of two so that a hash code selects one with a mask.</summary>
    private const int LockCount = 64;

    /// <summary>The locks, each shared by the connection strings whose hash codes select it.</summary>
    private static readonly object[] s_locks = CreateLocks();

    /// <summary>
    /// Creates a closed connection whose <see cref="SqliteConnection.Open" /> and <see cref="SqliteConnection.Close" />
    /// hold the lock for its connection string.
    /// </summary>
    /// <param name="connectionString">The connection string the connection is opened with.</param>
    /// <returns>A closed connection that the caller owns and disposes.</returns>
    public static SqliteConnection CreateConnection(string connectionString) =>
        new GatedConnection(connectionString, LockFor(connectionString));

    /// <summary>
    /// Closes and discards the idle pooled connections opened with a connection string, holding the connection string's
    /// lock so that the clear cannot reclaim a connection that another gated connection is opening or closing.
    /// </summary>
    /// <param name="connectionString">The connection string whose pool is cleared.</param>
    public static void ClearPool(string connectionString)
    {
        lock (LockFor(connectionString))
        {
            using var poolKey = new SqliteConnection(connectionString);
            SqliteConnection.ClearPool(poolKey);
        }
    }

    /// <summary>
    /// Returns the lock that serializes the opens, closes, and pool clears of the connections opened with a connection
    /// string.
    /// </summary>
    /// <param name="connectionString">The connection string whose lock is required.</param>
    /// <returns>
    /// The lock object, the same one for every connection string equal to <paramref name="connectionString" />.
    /// </returns>
    internal static object LockFor(string connectionString) =>
        s_locks[connectionString.GetHashCode(StringComparison.Ordinal) & (LockCount - 1)];

    /// <summary>
    /// Creates the locks the connection strings are spread across.
    /// </summary>
    /// <returns>An array of <see cref="LockCount" /> distinct lock objects.</returns>
    private static object[] CreateLocks()
    {
        var locks = new object[LockCount];
        for (int i = 0; i < locks.Length; i++)
            locks[i] = new object();

        return locks;
    }

    /// <summary>
    /// A <see cref="SqliteConnection" /> that holds the lock for its connection string while it opens and while it
    /// closes.
    /// </summary>
    private sealed class GatedConnection : SqliteConnection
    {
        /// <summary>The lock shared by every gated connection opened with an equal connection string.</summary>
        private readonly object _lock;

        /// <summary>
        /// Initializes a new instance of the <see cref="GatedConnection" /> class.
        /// </summary>
        /// <param name="connectionString">The connection string the connection is opened with.</param>
        /// <param name="gate">The lock that the connection's opens and closes hold.</param>
        public GatedConnection(string connectionString, object gate)
            : base(connectionString)
        {
            _lock = gate;
        }

        /// <inheritdoc />
        /// <remarks>
        /// Holds the connection string's lock while the pool leases the connection and attaches it.
        /// </remarks>
        public override void Open()
        {
            lock (_lock)
            {
                base.Open();
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// Holds the connection string's lock while the pool detaches the connection and takes it back.
        /// </remarks>
        public override void Close()
        {
            lock (_lock)
            {
                base.Close();
            }
        }
    }
}
