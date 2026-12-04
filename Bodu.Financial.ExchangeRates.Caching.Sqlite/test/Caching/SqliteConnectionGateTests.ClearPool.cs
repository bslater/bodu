// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteConnectionGateTests.ClearPool.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Microsoft.Data.Sqlite;

namespace Bodu.Caching;

/// <summary>
/// Verifies <see cref="SqliteConnectionGate.ClearPool" />.
/// </summary>
public sealed partial class SqliteConnectionGateTests
{
    /// <summary>
    /// Verifies that clearing the pool of a connection string waits while another thread holds that connection
    /// string's lock.
    /// </summary>
    [TestMethod]
    public void ClearPool_WhenLockIsHeld_ShouldWaitForTheLock()
    {
        string connectionString = NewConnectionString();

        AssertWaitsForLock(connectionString, () => SqliteConnectionGate.ClearPool(connectionString));
    }

    /// <summary>
    /// Verifies that clearing the pool of a file database leaves it usable, so a connection opened afterward still
    /// reads what an earlier connection wrote.
    /// </summary>
    [TestMethod]
    public void ClearPool_WhenConnectionsWereReturnedToThePool_ShouldLeaveTheDatabaseUsable()
    {
        string path = Path.Combine(Path.GetTempPath(), "bodu-exchange-rates-sqlite-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        try
        {
            using (SqliteConnection writer = SqliteConnectionGate.CreateConnection(connectionString))
            {
                writer.Open();
                using SqliteCommand command = writer.CreateCommand();
                command.CommandText = "CREATE TABLE t (v INTEGER); INSERT INTO t VALUES (7);";
                command.ExecuteNonQuery();
            }

            SqliteConnectionGate.ClearPool(connectionString);

            using SqliteConnection reader = SqliteConnectionGate.CreateConnection(connectionString);
            reader.Open();
            using SqliteCommand query = reader.CreateCommand();
            query.CommandText = "SELECT v FROM t;";

            Assert.AreEqual(7L, (long)query.ExecuteScalar()!);
        }
        finally
        {
            SqliteConnectionGate.ClearPool(connectionString);
            File.Delete(path);
        }
    }
}
