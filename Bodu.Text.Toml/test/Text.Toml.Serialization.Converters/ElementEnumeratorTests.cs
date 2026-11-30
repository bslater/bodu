// ---------------------------------------------------------------------------------------------------------------
// <copyright file="ElementEnumeratorTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace Bodu.Text.Toml.Serialization.Converters;

/// <summary>
/// Verifies that <see cref="ElementEnumerator{T}.Create" /> enumerates a collection given as an object exactly as the
/// enumerator created over the collection cast to <see cref="IEnumerable{T}" /> does, and fails the cast as it does.
/// </summary>
/// <remarks>
/// TOML compiles the shared source as these tests see it, and Bencode and YAML compile the same source.
/// </remarks>
[TestClass]
public sealed class ElementEnumeratorTests
{
    /// <summary>
    /// Gets collections of every shape the enumerator tells apart: arrays and lists of exactly the element type, empty
    /// and not, of a value type and a reference type, a list derived from <see cref="List{T}" />, and collections it
    /// walks through the interface.
    /// </summary>
    /// <value>One row per collection, with its name.</value>
    public static IEnumerable<object[]> Collections =>
    [
        ["int array", new[] { 3, 1, 2 }],
        ["empty int array", Array.Empty<int>()],
        ["int list", new List<int> { 3, 1, 2 }],
        ["empty int list", new List<int>()],
        ["derived int list", new DerivedList<int> { 7, 8 }],
        ["reversing int list", new ReversingList<int> { 1, 2, 3 }],
        ["int set", new HashSet<int> { 5, 4 }],
        ["int queue", new Queue<int>([9, 8, 7])],
        ["int collection", new Collection<int> { 1, 2 }],
        ["int sequence", Sequence(4)],
        ["string array", new[] { "b", "a" }],
        ["string list", new List<string> { "x", "y", "z" }],
        ["derived string list", new DerivedList<string> { "q" }],
        ["string sequence", Sequence(3).Select(static i => i.ToString(System.Globalization.CultureInfo.InvariantCulture))],
    ];

    /// <summary>
    /// Verifies that the elements enumerated from a collection given as an object are those the enumerator over the
    /// collection cast to <see cref="IEnumerable{T}" /> yields, in the same order.
    /// </summary>
    /// <param name="name">The collection's description.</param>
    /// <param name="collection">The collection.</param>
    [TestMethod]
    [DynamicData(nameof(Collections))]
    public void Create_WhenGivenACollection_ShouldEnumerateAsTheCastEnumeratorDoes(string name, object collection)
    {
        if (collection is IEnumerable<int> integers)
            CollectionAssert.AreEqual(Enumerate(new ElementEnumerator<int>(integers)), Enumerate(ElementEnumerator<int>.Create(collection)), name);
        else
            CollectionAssert.AreEqual(Enumerate(new ElementEnumerator<string>((IEnumerable<string>)collection)), Enumerate(ElementEnumerator<string>.Create(collection)), name);
    }

    /// <summary>
    /// Verifies that a list changed while it is enumerated fails as the list's own enumerator fails, with
    /// <see cref="InvalidOperationException" />.
    /// </summary>
    [TestMethod]
    public void Create_WhenAListChangesWhileEnumerated_ShouldThrowInvalidOperationException()
    {
        var list = new List<int> { 1, 2, 3 };

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (int element in ElementEnumerator<int>.Create(list))
                list.Add(element);
        });
    }

    /// <summary>
    /// Verifies that an object that is not a collection of the element type fails with the
    /// <see cref="InvalidCastException" /> its cast to <see cref="IEnumerable{T}" /> fails with, whether it is an array
    /// or list of another element type or not a collection at all.
    /// </summary>
    /// <param name="kind">Which object is given: an array, a list or an object.</param>
    [TestMethod]
    [DataRow("array")]
    [DataRow("list")]
    [DataRow("object")]
    public void Create_WhenGivenAnotherKindOfObject_ShouldThrowInvalidCastException(string kind)
    {
        object source = kind switch
        {
            "array" => new[] { 1L, 2L },
            "list" => new List<long> { 1L },
            _ => new object(),
        };

        _ = Assert.ThrowsExactly<InvalidCastException>(() =>
        {
            _ = ElementEnumerator<int>.Create(source);
        });
    }

    /// <summary>
    /// Enumerates the elements an enumerator yields.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="elements">The enumerator.</param>
    /// <returns>The elements, in order.</returns>
    private static List<T> Enumerate<T>(ElementEnumerator<T> elements)
    {
        var list = new List<T>();
        foreach (T element in elements)
            list.Add(element);

        return list;
    }

    /// <summary>
    /// Yields the integers from zero to one less than the count, as a sequence that is no collection.
    /// </summary>
    /// <param name="count">The number of integers.</param>
    /// <returns>The sequence.</returns>
    private static IEnumerable<int> Sequence(int count)
    {
        for (int i = 0; i < count; i++)
            yield return i;
    }

    /// <summary>
    /// A list derived from <see cref="List{T}" />, which the enumerator walks through the interface.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    private sealed class DerivedList<T>
        : List<T>
    {
    }

    /// <summary>
    /// A list derived from <see cref="List{T}" /> that reimplements its enumeration, yielding its elements in reverse,
    /// which only the interface reaches.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    private sealed class ReversingList<T>
        : List<T>, IEnumerable<T>
    {
        /// <inheritdoc />
        IEnumerator<T> IEnumerable<T>.GetEnumerator() =>
            this.AsEnumerable().Reverse().GetEnumerator();
    }
}
