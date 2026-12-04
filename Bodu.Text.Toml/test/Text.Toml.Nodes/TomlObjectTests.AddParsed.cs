// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObjectTests.AddParsed.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies <see cref="TomlObject.AddParsed" />, through which a node parse adds the members it reads to a table
/// created with room for them, and the parse that uses it.
/// </summary>
public partial class TomlObjectTests
{
    /// <summary>
    /// Verifies that adding as many members as a table was created with room for allocates nothing, so that a parse,
    /// which knows a table's member count, grows none of the table's storage.
    /// </summary>
    /// <param name="capacity">The number of members.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(8)]
    [DataRow(1000)]
    public void AddParsed_WhenTheTableHasRoomForItsMembers_ShouldNotAllocate(int capacity)
    {
        string[] keys = [.. Enumerable.Range(0, capacity).Select(i => i.ToString(CultureInfo.InvariantCulture))];
        TomlValue[] values = [.. Enumerable.Range(0, capacity).Select(i => TomlValue.Create(i))];
        var table = new TomlObject(default, capacity);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < capacity; i++)
            table.AddParsed(keys[i], values[i]);

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(capacity, table.Count);
        CollectionAssert.AreEqual(keys, table.Keys.ToArray());
    }

    /// <summary>
    /// Verifies that a member added by a parse is held as an added member is: under its name, in order, with the table
    /// as its parent, and with the table's name comparison.
    /// </summary>
    [TestMethod]
    public void AddParsed_WhenMembersAreAdded_ShouldHoldThemAsAddHolds()
    {
        TomlValue first = TomlValue.Create(1L);
        TomlValue second = TomlValue.Create(2L);
        var table = new TomlObject(new TomlNodeOptions { PropertyNameCaseInsensitive = true }, 2);

        table.AddParsed("Name", first);
        table.AddParsed("other", second);

        Assert.AreSame(table, first.Parent);
        Assert.AreSame(table, second.Parent);
        Assert.AreSame(first, table["NAME"]);
        CollectionAssert.AreEqual(new[] { "Name", "other" }, table.Keys.ToArray());
    }

    /// <summary>
    /// Verifies that a parsed table is a table like any other: its members can be replaced, removed and added after
    /// the parse, past the room the parse reserved, with the order and values a table built member by member has.
    /// </summary>
    [TestMethod]
    public void AddParsed_WhenAParsedTableIsEditedAfterTheParse_ShouldBehaveAsABuiltTable()
    {
        var parsed = (TomlObject)TomlNode.Parse("a = 1\nb = 2\nc = 3\n"u8)!;
        var built = new TomlObject { ["a"] = 1L, ["b"] = 2L, ["c"] = 3L };

        foreach (TomlObject table in (TomlObject[])[parsed, built])
        {
            _ = table.Remove("a");
            table["d"] = 4L;
            table["b"] = 20L;
            table.Add("e", TomlValue.Create(5L));
            _ = table.Remove("d");
            table["a"] = 6L;
        }

        Assert.IsTrue(TomlNode.DeepEquals(built, parsed));
        CollectionAssert.AreEqual(built.Keys.ToArray(), parsed.Keys.ToArray());
        Assert.AreEqual(built.ToString(), parsed.ToString());
    }
}
