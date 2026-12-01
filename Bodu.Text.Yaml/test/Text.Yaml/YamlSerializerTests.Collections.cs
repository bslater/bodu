// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlSerializerTests.Collections.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies that a YAML sequence binds to each collection shape the converter materializes specially, rather than
/// only to the list-like shapes it can populate through <c>Add</c>, and that a list or an array is materialized as one
/// filled element by element is, whatever the number of elements read.
/// </summary>
/// <remarks>
/// Queue, Stack and the three concurrent collections each need their own materializer because none of them exposes
/// an <c>Add</c> method, so each is a distinct path through the collection converter.
/// </remarks>
public partial class YamlSerializerTests
{
    /// <summary>The sequence every collection case in this file binds.</summary>
    private const string Sequence = "- 1\n- 2\n- 3\n";

    /// <summary>
    /// Verifies that a sequence binds to a <see cref="Queue{T}" /> preserving document order, so the first element
    /// of the document is the head of the queue.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTargetIsQueue_ShouldPreserveDocumentOrder()
    {
        Queue<int> queue = YamlSerializer.Deserialize<Queue<int>>(Sequence)!;

        Assert.AreEqual(3, queue.Count);
        Assert.AreEqual(1, queue.Peek());
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, queue.ToArray());
    }

    /// <summary>
    /// Verifies that a sequence binds to a <see cref="Stack{T}" />, pushing in document order so the last element of
    /// the document ends up on top.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTargetIsStack_ShouldPushInDocumentOrder()
    {
        Stack<int> stack = YamlSerializer.Deserialize<Stack<int>>(Sequence)!;

        Assert.AreEqual(3, stack.Count);
        Assert.AreEqual(3, stack.Peek());
    }

    /// <summary>
    /// Verifies that a sequence binds to a <see cref="ConcurrentQueue{T}" /> preserving document order.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTargetIsConcurrentQueue_ShouldPreserveDocumentOrder()
    {
        ConcurrentQueue<int> queue = YamlSerializer.Deserialize<ConcurrentQueue<int>>(Sequence)!;

        Assert.AreEqual(3, queue.Count);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, queue.ToArray());
    }

    /// <summary>
    /// Verifies that a sequence binds to a <see cref="ConcurrentStack{T}" />, with the last element of the document
    /// on top.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTargetIsConcurrentStack_ShouldPushInDocumentOrder()
    {
        ConcurrentStack<int> stack = YamlSerializer.Deserialize<ConcurrentStack<int>>(Sequence)!;

        Assert.AreEqual(3, stack.Count);
        Assert.IsTrue(stack.TryPeek(out int top));
        Assert.AreEqual(3, top);
    }

    /// <summary>
    /// Verifies that a sequence binds to a <see cref="ConcurrentBag{T}" />. A bag is unordered, so only membership
    /// is asserted.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenTargetIsConcurrentBag_ShouldContainEveryElement()
    {
        ConcurrentBag<int> bag = YamlSerializer.Deserialize<ConcurrentBag<int>>(Sequence)!;

        Assert.AreEqual(3, bag.Count);
        CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, bag.ToArray());
    }

    /// <summary>
    /// Verifies that an empty sequence binds to each specially-materialized shape without faulting.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenSequenceIsEmpty_ShouldBindEmptyCollections()
    {
        const string empty = "[]";

        Assert.AreEqual(0, YamlSerializer.Deserialize<Queue<int>>(empty)!.Count);
        Assert.AreEqual(0, YamlSerializer.Deserialize<Stack<int>>(empty)!.Count);
        Assert.AreEqual(0, YamlSerializer.Deserialize<ConcurrentQueue<int>>(empty)!.Count);
        Assert.AreEqual(0, YamlSerializer.Deserialize<ConcurrentStack<int>>(empty)!.Count);
        Assert.AreEqual(0, YamlSerializer.Deserialize<ConcurrentBag<int>>(empty)!.Count);
    }

    /// <summary>
    /// Verifies that a sequence read as a <see cref="List{T}" /> holds every element in order with the capacity a list
    /// created empty has once that many elements are added to it one at a time.
    /// </summary>
    /// <param name="count">The number of elements in the sequence.</param>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(17)]
    [DataRow(100)]
    [DataRow(1025)]
    public void Deserialize_WhenSequenceIsReadAsList_ShouldHaveTheCapacityOfAListGrownElementByElement(int count)
    {
        List<int> list = YamlSerializer.Deserialize<List<int>>(FlowSequence(count))!;

        CollectionAssert.AreEqual(Enumerable.Range(0, count).ToList(), list);
        Assert.AreEqual(GrownCapacity(count), list.Capacity);
    }

    /// <summary>
    /// Verifies that a sequence read as an array holds every element in order.
    /// </summary>
    /// <param name="count">The number of elements in the sequence.</param>
    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(17)]
    [DataRow(1025)]
    public void Deserialize_WhenSequenceIsReadAsArray_ShouldHoldEveryElementInOrder(int count)
    {
        int[] array = YamlSerializer.Deserialize<int[]>(FlowSequence(count))!;

        CollectionAssert.AreEqual(Enumerable.Range(0, count).ToArray(), array);
    }

    /// <summary>
    /// Verifies that an empty sequence read as an array is the empty array <see cref="List{T}.ToArray" /> returns,
    /// which is the empty array of <see cref="List{T}" /> itself.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenEmptySequenceIsReadAsArray_ShouldReturnTheEmptyArrayOfList()
    {
        Assert.AreSame(new List<int>().ToArray(), YamlSerializer.Deserialize<int[]>("[]"));
        Assert.AreSame(new List<string>().ToArray(), YamlSerializer.Deserialize<string[]>("[]"));
    }

    /// <summary>
    /// Verifies that, when an element converter reads more or fewer tokens than its element holds, so that more or
    /// fewer elements are read than the sequence holds, the list or array read holds the elements read, a list with the
    /// capacity of a list grown element by element to their number.
    /// </summary>
    /// <param name="yaml">The sequence.</param>
    /// <param name="tokens">The number of tokens the element converter reads past the start of each element.</param>
    /// <param name="expectedCount">The number of elements expected to be read.</param>
    [TestMethod]
    [DataRow("[1, 2, 3, 4, 5, 6, 7, 8, 9]", 1, 5)]
    [DataRow("[1, 2, 3, 4, 5, 6, 7, 8, 9]", 2, 3)]
    [DataRow("[[1, 2, 3, 4, 5, 6], b, c, d]", 0, 7)]
    [DataRow("[[1, 2], [3, 4]]", 0, 3)]
    [DataRow("[[1, 2], [3, 4]]", 2, 1)]
    public void Deserialize_WhenElementConverterReadsTooFewOrTooManyTokens_ShouldHoldTheElementsRead(string yaml, int tokens, int expectedCount)
    {
        var options = new YamlSerializerOptions { Converters = { new TokenSkippingConverter(tokens) } };

        List<MisreadInner> list = YamlSerializer.Deserialize<List<MisreadInner>>(yaml, options)!;
        MisreadInner[] array = YamlSerializer.Deserialize<MisreadInner[]>(yaml, options)!;

        Assert.AreEqual(expectedCount, list.Count, "The list's count.");
        Assert.AreEqual(GrownCapacity(expectedCount), list.Capacity, "The list's capacity.");
        Assert.AreEqual(expectedCount, array.Length, "The array's length.");
    }

    /// <summary>
    /// Verifies that, after an element of an array or a list fails to bind part-way through its sequence, the next
    /// sequences read on the thread, of either shape and of either size, hold every element.
    /// </summary>
    [TestMethod]
    public void Deserialize_WhenAnElementFailsPartWay_ShouldReadTheNextSequencesInFull()
    {
        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<int[]>("[1, 2, x, 4]");
        });
        _ = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<List<int>>("[1, 2, x, 4]");
        });

        CollectionAssert.AreEqual(Enumerable.Range(0, 5).ToArray(), YamlSerializer.Deserialize<int[]>(FlowSequence(5)));
        CollectionAssert.AreEqual(Enumerable.Range(0, 2000).ToArray(), YamlSerializer.Deserialize<int[]>(FlowSequence(2000)));
        List<int> list = YamlSerializer.Deserialize<List<int>>(FlowSequence(5))!;
        CollectionAssert.AreEqual(Enumerable.Range(0, 5).ToList(), list);
        Assert.AreEqual(GrownCapacity(5), list.Capacity);
    }

    /// <summary>
    /// Writes a flow sequence of the integers from zero.
    /// </summary>
    /// <param name="count">The number of integers.</param>
    /// <returns>The sequence.</returns>
    private static string FlowSequence(int count) =>
        "[" + string.Join(", ", Enumerable.Range(0, count).Select(i => i.ToString(CultureInfo.InvariantCulture))) + "]";

    /// <summary>
    /// Gets the capacity a list created empty has once a number of elements are added to it one at a time.
    /// </summary>
    /// <param name="count">The number of elements.</param>
    /// <returns>The capacity.</returns>
    private static int GrownCapacity(int count)
    {
        var list = new List<int>();
        for (int i = 0; i < count; i++)
            list.Add(i);

        return list.Capacity;
    }
}
