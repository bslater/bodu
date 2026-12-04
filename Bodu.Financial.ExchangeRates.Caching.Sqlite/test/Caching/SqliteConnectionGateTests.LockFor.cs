// ---------------------------------------------------------------------------------------------------------------
// <copyright file="SqliteConnectionGateTests.LockFor.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Caching;

/// <summary>
/// Verifies <see cref="SqliteConnectionGate.LockFor" />.
/// </summary>
public sealed partial class SqliteConnectionGateTests
{
    /// <summary>
    /// Verifies that equal connection strings held in different string instances share one lock, so that every cache
    /// over one connection string is serialized with the others.
    /// </summary>
    [TestMethod]
    public void LockFor_WhenConnectionStringsAreEqual_ShouldReturnTheSameLock()
    {
        string connectionString = NewConnectionString();
        string copy = new(connectionString.AsSpan());

        Assert.AreNotSame(connectionString, copy);
        Assert.AreSame(SqliteConnectionGate.LockFor(connectionString), SqliteConnectionGate.LockFor(copy));
    }
}
