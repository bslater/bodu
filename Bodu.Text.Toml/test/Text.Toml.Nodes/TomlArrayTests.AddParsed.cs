// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlArrayTests.AddParsed.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies <see cref="TomlArray.AddParsed" />, through which a node parse adds the elements it reads to an array
/// created with room for them.
/// </summary>
public partial class TomlArrayTests
{
    /// <summary>
    /// Verifies that an element added by a parse is held as an added element is: in order, with the array as its
    /// parent, so that the array, once edited, behaves as one built element by element.
    /// </summary>
    [TestMethod]
    public void AddParsed_WhenElementsAreAdded_ShouldHoldThemAsAddHolds()
    {
        TomlValue first = TomlValue.Create(1L);
        var second = new TomlObject();
        TomlValue third = TomlValue.Create("three");
        var parsed = new TomlArray();
        parsed.EnsureCapacity(3);

        parsed.AddParsed(first);
        parsed.AddParsed(second);
        parsed.AddParsed(third);

        Assert.AreEqual(3, parsed.Count);
        Assert.AreSame(first, parsed[0]);
        Assert.AreSame(second, parsed[1]);
        Assert.AreSame(third, parsed[2]);
        Assert.AreSame(parsed, first.Parent);
        Assert.AreSame(parsed, second.Parent);
        Assert.AreSame(parsed, third.Parent);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            new TomlArray().Add(second);
        });

        parsed.RemoveAt(1);
        Assert.IsNull(second.Parent);
        CollectionAssert.AreEqual(new TomlNode?[] { first, third }, parsed.ToArray());
    }

    /// <summary>
    /// Verifies that adding as many elements as an array was given room for allocates nothing, so that a parse, which
    /// knows an array's length, grows none of the array's storage.
    /// </summary>
    /// <param name="capacity">The number of elements.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(1000)]
    public void AddParsed_WhenTheArrayHasRoomForItsElements_ShouldNotAllocate(int capacity)
    {
        TomlValue[] values = [.. Enumerable.Range(0, capacity).Select(i => TomlValue.Create(i))];
        var array = new TomlArray();
        array.EnsureCapacity(capacity);

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (TomlValue value in values)
            array.AddParsed(value);

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(capacity, array.Count);
    }
}
