// ---------------------------------------------------------------------------------------------------------------
// <copyright file="EntryEnumeratorTests.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace Bodu.Text.Toml.Serialization.Converters;

/// <summary>
/// Verifies that <see cref="EntryEnumerator{TKey, TValue}.Create" /> enumerates a dictionary given as an object
/// exactly as the enumerator created over the dictionary cast to <see cref="IEnumerable{T}" /> does, and fails the cast
/// as it does.
/// </summary>
/// <remarks>
/// TOML compiles the shared source as these tests see it, and Bencode and YAML compile the same source.
/// </remarks>
[TestClass]
public sealed class EntryEnumeratorTests
{
    /// <summary>
    /// Gets dictionaries of every shape the enumerator tells apart: a dictionary of exactly
    /// <see cref="Dictionary{TKey, TValue}" />, empty and not, one derived from it, and dictionaries it walks through the
    /// interface.
    /// </summary>
    /// <value>One row per dictionary, with its name.</value>
    public static IEnumerable<object[]> Dictionaries =>
    [
        ["dictionary", new Dictionary<string, int> { ["b"] = 2, ["a"] = 1, ["c"] = 3 }],
        ["empty dictionary", new Dictionary<string, int>()],
        ["dictionary with removals", WithRemovals()],
        ["derived dictionary", new DerivedDictionary { ["z"] = 26 }],
        ["reversing dictionary", new ReversingDictionary { ["first"] = 1, ["second"] = 2, ["third"] = 3 }],
        ["sorted dictionary", new SortedDictionary<string, int> { ["y"] = 25, ["x"] = 24 }],
        ["read-only dictionary", new ReadOnlyDictionary<string, int>(new Dictionary<string, int> { ["k"] = 11 })],
        ["entry list", new List<KeyValuePair<string, int>> { new("p", 16), new("p", 17) }],
    ];

    /// <summary>
    /// Verifies that the entries enumerated from a dictionary given as an object are those the enumerator over the
    /// dictionary cast to <see cref="IEnumerable{T}" /> yields, in the same order.
    /// </summary>
    /// <param name="name">The dictionary's description.</param>
    /// <param name="dictionary">The dictionary.</param>
    [TestMethod]
    [DynamicData(nameof(Dictionaries))]
    public void Create_WhenGivenADictionary_ShouldEnumerateAsTheCastEnumeratorDoes(string name, object dictionary)
    {
        var expected = new List<KeyValuePair<string, int>>();
        foreach (KeyValuePair<string, int> entry in new EntryEnumerator<string, int>((IEnumerable<KeyValuePair<string, int>>)dictionary))
            expected.Add(entry);

        var actual = new List<KeyValuePair<string, int>>();
        foreach (KeyValuePair<string, int> entry in EntryEnumerator<string, int>.Create(dictionary))
            actual.Add(entry);

        CollectionAssert.AreEqual(expected, actual, name);
    }

    /// <summary>
    /// Verifies that a dictionary changed while it is enumerated fails as the dictionary's own enumerator fails, with
    /// <see cref="InvalidOperationException" />.
    /// </summary>
    [TestMethod]
    public void Create_WhenADictionaryChangesWhileEnumerated_ShouldThrowInvalidOperationException()
    {
        var dictionary = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (KeyValuePair<string, int> entry in EntryEnumerator<string, int>.Create(dictionary))
                dictionary[entry.Key + "!"] = entry.Value;
        });
    }

    /// <summary>
    /// Verifies that an object that is not a sequence of the entry type fails with the
    /// <see cref="InvalidCastException" /> its cast fails with, whether it is a dictionary of other types or not a
    /// dictionary at all.
    /// </summary>
    /// <param name="kind">Which object is given: a dictionary or an object.</param>
    [TestMethod]
    [DataRow("dictionary")]
    [DataRow("object")]
    public void Create_WhenGivenAnotherKindOfObject_ShouldThrowInvalidCastException(string kind)
    {
        object source = kind == "dictionary" ? new Dictionary<string, long> { ["a"] = 1 } : new object();

        _ = Assert.ThrowsExactly<InvalidCastException>(() =>
        {
            _ = EntryEnumerator<string, int>.Create(source);
        });
    }

    /// <summary>
    /// Creates a dictionary whose entries were added and some removed, so its enumeration order is not the order of
    /// insertion.
    /// </summary>
    /// <returns>The dictionary.</returns>
    private static Dictionary<string, int> WithRemovals()
    {
        var dictionary = new Dictionary<string, int>();
        for (int i = 0; i < 6; i++)
            dictionary["k" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)] = i;

        _ = dictionary.Remove("k1");
        _ = dictionary.Remove("k3");
        dictionary["late"] = 9;
        return dictionary;
    }

    /// <summary>
    /// A dictionary derived from <see cref="Dictionary{TKey, TValue}" />, which the enumerator walks through the
    /// interface.
    /// </summary>
    private sealed class DerivedDictionary
        : Dictionary<string, int>
    {
    }

    /// <summary>
    /// A dictionary derived from <see cref="Dictionary{TKey, TValue}" /> that reimplements its enumeration, yielding its
    /// entries in reverse, which only the interface reaches.
    /// </summary>
    private sealed class ReversingDictionary
        : Dictionary<string, int>, IEnumerable<KeyValuePair<string, int>>
    {
        /// <inheritdoc />
        IEnumerator<KeyValuePair<string, int>> IEnumerable<KeyValuePair<string, int>>.GetEnumerator() =>
            this.ToList().AsEnumerable().Reverse().GetEnumerator();
    }
}
