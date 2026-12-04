// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlArrayTests.EnsureCapacity.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies <see cref="TomlArray.EnsureCapacity" />, the room a parse reserves for an array's elements before it reads
/// them, which changes nothing the array holds or does.
/// </summary>
public partial class TomlArrayTests
{
    /// <summary>
    /// Verifies that an empty array given room for its elements stays empty and keeps the elements added to it in
    /// order, as their parent, whether it was given room for fewer of them, exactly as many, or more.
    /// </summary>
    /// <param name="capacity">The number of elements the array is given room for.</param>
    [TestMethod]
    [DataRow(0, DisplayName = "no room")]
    [DataRow(1, DisplayName = "room for one element")]
    [DataRow(3, DisplayName = "room for every element")]
    [DataRow(64, DisplayName = "room for more elements")]
    public void EnsureCapacity_WhenArrayIsEmpty_ShouldKeepElementsAddedLaterInOrder(int capacity)
    {
        var array = new TomlArray();
        array.EnsureCapacity(capacity);
        Assert.AreEqual(0, array.Count, "The count before any element is added.");

        TomlNode?[] items = [TomlValue.Create(1L), null, TomlValue.Create("two")];
        foreach (TomlNode? item in items)
            array.Add(item);

        Assert.AreEqual(items.Length, array.Count);
        for (int i = 0; i < items.Length; i++)
            Assert.AreSame(items[i], array[i], $"The element at {i}.");

        Assert.AreSame(array, items[0]!.Parent);
        Assert.AreSame(array, items[2]!.Parent);
    }

    /// <summary>
    /// Verifies that giving an array that already holds elements room for more, or for fewer than it holds, keeps its
    /// elements, their order, and their parent.
    /// </summary>
    /// <param name="capacity">The number of elements the array is given room for.</param>
    [TestMethod]
    [DataRow(1, DisplayName = "room for fewer elements")]
    [DataRow(2, DisplayName = "room for the elements it holds")]
    [DataRow(100, DisplayName = "room for more elements")]
    public void EnsureCapacity_WhenArrayHoldsElements_ShouldKeepThem(int capacity)
    {
        var first = TomlValue.Create(1L);
        var second = TomlValue.Create(2L);
        var array = new TomlArray(first, second);

        array.EnsureCapacity(capacity);

        Assert.AreEqual(2, array.Count);
        Assert.AreSame(first, array[0]);
        Assert.AreSame(second, array[1]);
        Assert.AreSame(array, first.Parent);
        Assert.AreSame(array, second.Parent);
    }
}
