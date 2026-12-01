// ---------------------------------------------------------------------------------------------------------------
// <copyright file="CollectionConverterTests.GrownListCapacity.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml.Serialization.Converters;

/// <summary>
/// Verifies <see cref="CollectionConverter{TCollection, TElement}.GrownListCapacity" />, the capacity a list the
/// converter returns is given for the elements it holds.
/// </summary>
public partial class CollectionConverterTests
{
    /// <summary>
    /// Verifies that, for every number of elements from none to 5,000, the capacity is the one a list created empty has
    /// once the runtime has added that many elements to it one at a time.
    /// </summary>
    [TestMethod]
    public void GrownListCapacity_ForEveryCountToFiveThousand_ShouldBeTheCapacityOfAListGrownElementByElement()
    {
        var list = new List<int>();
        for (int count = 0; count <= 5_000; count++)
        {
            Assert.AreEqual(list.Capacity, CollectionConverter<List<int>, int>.GrownListCapacity(count), $"The capacity for {count} elements.");
            list.Add(count);
        }
    }

    /// <summary>
    /// Verifies that the capacity of the largest number of elements a list is sized for in advance is that number, a
    /// power of two, which a list created empty doubles its room to.
    /// </summary>
    [TestMethod]
    public void GrownListCapacity_WhenCountIsTheLargestPresized_ShouldBeThatCount()
    {
        int largest = CollectionConverter<List<int>, int>.MaxPresizedCount;

        Assert.AreEqual(largest, CollectionConverter<List<int>, int>.GrownListCapacity(largest));
        Assert.AreEqual(largest, CollectionConverter<List<int>, int>.GrownListCapacity((largest / 2) + 1));
    }
}
