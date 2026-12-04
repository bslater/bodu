// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlKeyIndexTests.Find.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

public sealed partial class TomlKeyIndexTests
{
    /// <summary>
    /// Verifies that an index that holds nothing finds nothing.
    /// </summary>
    [TestMethod]
    public void Find_WhenIndexIsEmpty_ShouldReturnMinusOne()
    {
        KeyStore store = Store("a");
        TomlKeyIndex index = default;

        Assert.AreEqual(-1, Find(index, store, table: 0, "a"));
    }

    /// <summary>
    /// Verifies that the same key in two tables finds each table's own child, and that a key in a table that does not
    /// hold it finds nothing.
    /// </summary>
    [TestMethod]
    public void Find_WhenKeyIsInTwoTables_ShouldFindEachTablesOwnChild()
    {
        KeyStore store = Store("name", "name", "port");
        TomlKeyIndex index = default;
        AddAll(ref index, store, row => row == 2 ? 7 : 3);

        Assert.AreEqual(1, Find(index, store, table: 3, "name"));
        Assert.AreEqual(2, Find(index, store, table: 7, "name"));
        Assert.AreEqual(3, Find(index, store, table: 3, "port"));
        Assert.AreEqual(-1, Find(index, store, table: 7, "port"));
        Assert.AreEqual(-1, Find(index, store, table: 5, "name"));
        index.Release();
    }

    /// <summary>
    /// Verifies that a key that only starts or ends like a key the index holds, or that differs from one in case, finds
    /// nothing, since a key is found by all of its bytes.
    /// </summary>
    /// <param name="key">The key to look up.</param>
    [TestMethod]
    [DataRow("nam", DisplayName = "prefix")]
    [DataRow("names", DisplayName = "longer")]
    [DataRow("Name", DisplayName = "case")]
    [DataRow("", DisplayName = "empty")]
    [DataRow("é", DisplayName = "non-ASCII")]
    public void Find_WhenKeyDiffersFromEveryKeyHeld_ShouldReturnMinusOne(string key)
    {
        KeyStore store = Store("name", "port", "user");
        TomlKeyIndex index = default;
        AddAll(ref index, store, _ => 0);

        Assert.AreEqual(-1, Find(index, store, table: 0, key));
        index.Release();
    }

    /// <summary>
    /// Verifies that an empty key and a non-ASCII key the index holds are found like any other.
    /// </summary>
    [TestMethod]
    public void Find_WhenKeyIsEmptyOrNonAscii_ShouldFindItsChild()
    {
        KeyStore store = Store("", "été", "\U0001F600");
        TomlKeyIndex index = default;
        AddAll(ref index, store, _ => 0);

        Assert.AreEqual(1, Find(index, store, table: 0, ""));
        Assert.AreEqual(2, Find(index, store, table: 0, "été"));
        Assert.AreEqual(3, Find(index, store, table: 0, "\U0001F600"));
        index.Release();
    }
}
