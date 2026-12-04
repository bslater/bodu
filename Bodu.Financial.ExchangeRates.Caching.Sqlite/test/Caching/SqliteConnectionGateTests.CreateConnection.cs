// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteConnectionGateTests.CreateConnection.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Data;
using Microsoft.Data.Sqlite;

namespace Bodu.Caching;

/// <summary>
/// Verifies the connections <see cref="SqliteConnectionGate.CreateConnection" /> creates.
/// </summary>
public sealed partial class SqliteConnectionGateTests
{
    /// <summary>
    /// Verifies that a created connection opens a working connection to the database its connection string names.
    /// </summary>
    [TestMethod]
    public void CreateConnection_WhenOpened_ShouldRunStatements()
    {
        using SqliteConnection connection = SqliteConnectionGate.CreateConnection(NewConnectionString());
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT 42;";

        Assert.AreEqual(42L, (long)command.ExecuteScalar()!);
    }

    /// <summary>
    /// Verifies that opening a created connection waits while another thread holds the lock of its connection string,
    /// then opens the connection.
    /// </summary>
    [TestMethod]
    public void CreateConnection_WhenOpenedWhileLockIsHeld_ShouldWaitForTheLock()
    {
        string connectionString = NewConnectionString();
        using SqliteConnection connection = SqliteConnectionGate.CreateConnection(connectionString);

        AssertWaitsForLock(connectionString, connection.Open);

        Assert.AreEqual(ConnectionState.Open, connection.State);
    }

    /// <summary>
    /// Verifies that closing a created connection waits while another thread holds the lock of its connection string,
    /// then closes the connection.
    /// </summary>
    [TestMethod]
    public void CreateConnection_WhenClosedWhileLockIsHeld_ShouldWaitForTheLock()
    {
        string connectionString = NewConnectionString();
        using SqliteConnection connection = SqliteConnectionGate.CreateConnection(connectionString);
        connection.Open();

        AssertWaitsForLock(connectionString, connection.Close);

        Assert.AreEqual(ConnectionState.Closed, connection.State);
    }

    /// <summary>
    /// Verifies that disposing an open created connection waits while another thread holds the lock of its connection
    /// string, since disposing the connection closes it.
    /// </summary>
    [TestMethod]
    public void CreateConnection_WhenDisposedWhileLockIsHeld_ShouldWaitForTheLock()
    {
        string connectionString = NewConnectionString();
        SqliteConnection connection = SqliteConnectionGate.CreateConnection(connectionString);
        connection.Open();

        AssertWaitsForLock(connectionString, connection.Dispose);

        Assert.AreEqual(ConnectionState.Closed, connection.State);
    }
}
