// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentTests.Enumeration.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;
using System.Text;
using Bodu.Text.Toml.Document;
using Bodu.Text.Toml.Nodes;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the enumerator semantics of <see cref="TomlElement.ArrayEnumerator" /> and
/// <see cref="TomlElement.ObjectEnumerator" />: independent nested walks, reset behavior, stable exhaustion, and
/// subtree skipping between siblings.
/// </summary>
public partial class TomlDocumentTests
{
    /// <summary>
    /// Verifies that enumerating the same array element twice yields the same sequence, because
    /// <see cref="TomlElement.ArrayEnumerator.GetEnumerator" /> returns a freshly positioned copy.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenEnumeratedTwice_ShouldYieldSameSequence()
    {
        using var document = TomlDocument.Parse("a = [1, 2, 3]\n");
        TomlElement.ArrayEnumerator enumerable = document.RootElement.GetProperty("a").EnumerateArray();

        List<long> first = [];
        foreach (TomlElement element in enumerable)
            first.Add(element.GetInt64());

        List<long> second = [];
        foreach (TomlElement element in enumerable)
            second.Add(element.GetInt64());

        CollectionAssert.AreEqual(new[] { 1L, 2L, 3L }, first);
        CollectionAssert.AreEqual(first, second);
    }

    /// <summary>
    /// Verifies that a nested <see langword="foreach" /> over the same array element walks independently of the outer
    /// enumeration.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenNestedForeachOverSameArray_ShouldWalkIndependently()
    {
        using var document = TomlDocument.Parse("a = [1, 2]\n");
        TomlElement array = document.RootElement.GetProperty("a");

        List<string> pairs = [];
        foreach (TomlElement outer in array.EnumerateArray())
        {
            foreach (TomlElement inner in array.EnumerateArray())
                pairs.Add($"{outer.GetInt64()}:{inner.GetInt64()}");
        }

        CollectionAssert.AreEqual(new[] { "1:1", "1:2", "2:1", "2:2" }, pairs);
    }

    /// <summary>
    /// Verifies that a nested <see langword="foreach" /> over the same table element walks independently of the outer
    /// enumeration.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenNestedForeachOverSameTable_ShouldWalkIndependently()
    {
        using var document = TomlDocument.Parse("a = 1\nb = 2\n");
        TomlElement root = document.RootElement;

        List<string> pairs = [];
        foreach (TomlProperty outer in root.EnumerateObject())
        {
            foreach (TomlProperty inner in root.EnumerateObject())
                pairs.Add($"{outer.Name}:{inner.Name}");
        }

        CollectionAssert.AreEqual(new[] { "a:a", "a:b", "b:a", "b:b" }, pairs);
    }

    /// <summary>
    /// Verifies that <see cref="TomlElement.ArrayEnumerator.MoveNext" /> keeps returning <see langword="false" /> once
    /// the array is exhausted.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenMoveNextCalledPastEnd_ShouldKeepReturningFalse()
    {
        using var document = TomlDocument.Parse("a = [1]\n");
        TomlElement.ArrayEnumerator enumerator = document.RootElement.GetProperty("a").EnumerateArray();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.IsFalse(enumerator.MoveNext());
        Assert.IsFalse(enumerator.MoveNext());
    }

    /// <summary>
    /// Verifies that <see cref="TomlElement.ObjectEnumerator.MoveNext" /> keeps returning <see langword="false" />
    /// once the table is exhausted.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenMoveNextCalledPastEnd_ShouldKeepReturningFalse()
    {
        using var document = TomlDocument.Parse("a = 1\n");
        TomlElement.ObjectEnumerator enumerator = document.RootElement.EnumerateObject();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.IsFalse(enumerator.MoveNext());
        Assert.IsFalse(enumerator.MoveNext());
    }

    /// <summary>
    /// Verifies that <see cref="TomlElement.ArrayEnumerator.Reset" /> repositions the enumerator before the first
    /// element.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenReset_ShouldRestartFromFirstElement()
    {
        using var document = TomlDocument.Parse("a = [1, 2]\n");
        TomlElement.ArrayEnumerator enumerator = document.RootElement.GetProperty("a").EnumerateArray();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.IsTrue(enumerator.MoveNext());
        enumerator.Reset();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.AreEqual(1L, enumerator.Current.GetInt64());
    }

    /// <summary>
    /// Verifies that <see cref="TomlElement.ObjectEnumerator.Reset" /> repositions the enumerator before the first
    /// pair.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenReset_ShouldRestartFromFirstPair()
    {
        using var document = TomlDocument.Parse("a = 1\nb = 2\n");
        TomlElement.ObjectEnumerator enumerator = document.RootElement.EnumerateObject();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.IsTrue(enumerator.MoveNext());
        enumerator.Reset();

        Assert.IsTrue(enumerator.MoveNext());
        Assert.AreEqual("a", enumerator.Current.Name);
    }

    /// <summary>
    /// Verifies that <see cref="TomlElement.ArrayEnumerator" /> yields every element in order through its
    /// <see cref="IEnumerable{T}" /> interface, as LINQ consumes it.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenConsumedAsGenericEnumerable_ShouldYieldEveryElementInOrder()
    {
        using var document = TomlDocument.Parse("a = [1, 2, 3]\n");
        IEnumerable<TomlElement> elements = document.RootElement.GetProperty("a").EnumerateArray();

        long[] values = elements.Select(element => element.GetInt64()).ToArray();

        CollectionAssert.AreEqual(new long[] { 1, 2, 3 }, values);
    }

    /// <summary>
    /// Verifies that <see cref="TomlElement.ArrayEnumerator" /> yields every element in order, boxed, through the
    /// non-generic <see cref="IEnumerable" /> and <see cref="IEnumerator" /> interfaces.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenConsumedAsNonGenericEnumerable_ShouldYieldEveryElementInOrder()
    {
        using var document = TomlDocument.Parse("a = [1, 2]\n");
        IEnumerable elements = document.RootElement.GetProperty("a").EnumerateArray();

        var values = new List<long>();
        IEnumerator enumerator = elements.GetEnumerator();
        while (enumerator.MoveNext())
            values.Add(((TomlElement)enumerator.Current).GetInt64());

        CollectionAssert.AreEqual(new long[] { 1, 2 }, values);
    }

    /// <summary>
    /// Verifies that <see cref="TomlElement.ObjectEnumerator" /> yields every property in order, boxed, through the
    /// non-generic <see cref="IEnumerable" /> and <see cref="IEnumerator" /> interfaces.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenConsumedAsNonGenericEnumerable_ShouldYieldEveryPropertyInOrder()
    {
        using var document = TomlDocument.Parse("a = 1\nb = 2\n");
        IEnumerable properties = document.RootElement.EnumerateObject();

        var names = new List<string>();
        IEnumerator enumerator = properties.GetEnumerator();
        while (enumerator.MoveNext())
            names.Add(((TomlProperty)enumerator.Current).Name);

        CollectionAssert.AreEqual(new[] { "a", "b" }, names);
    }

    /// <summary>
    /// Verifies that enumerating an empty array yields nothing.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenArrayEmpty_ShouldYieldNothing()
    {
        using var document = TomlDocument.Parse("a = []\n");

        int count = 0;
        foreach (TomlElement element in document.RootElement.GetProperty("a").EnumerateArray())
            count++;

        Assert.AreEqual(0, count);
    }

    /// <summary>
    /// Verifies that enumerating an empty table yields nothing.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenTableEmpty_ShouldYieldNothing()
    {
        using var document = TomlDocument.Parse("a = {}\n");

        int count = 0;
        foreach (TomlProperty property in document.RootElement.GetProperty("a").EnumerateObject())
            count++;

        Assert.AreEqual(0, count);
    }

    /// <summary>
    /// Verifies that the object enumerator skips each value's whole subtree, so pairs after container values are
    /// reached correctly and in document order.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenValuesAreContainers_ShouldSkipSubtreesBetweenPairs()
    {
        using var document = TomlDocument.Parse("a = [1, 2]\nb = {x = 3}\nc = 4\n");

        List<string> names = [];
        List<TomlValueKind> kinds = [];
        foreach (TomlProperty property in document.RootElement.EnumerateObject())
        {
            names.Add(property.Name);
            kinds.Add(property.Value.ValueKind);
        }

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, names);
        CollectionAssert.AreEqual(
            new[] { TomlValueKind.Array, TomlValueKind.Table, TomlValueKind.Integer },
            kinds);
    }

    /// <summary>
    /// Verifies that the array enumerator yields elements of an array of tables in document order, skipping each
    /// table's pairs between elements.
    /// </summary>
    [TestMethod]
    public void EnumerateArray_WhenArrayOfTables_ShouldYieldTablesInDocumentOrder()
    {
        using var document = TomlDocument.Parse(
            "[[p]]\nname = \"first\"\nsize = 1\n\n[[p]]\nname = \"second\"\n");

        List<string> names = [];
        foreach (TomlElement element in document.RootElement.GetProperty("p").EnumerateArray())
            names.Add(element.GetProperty("name").GetString());

        CollectionAssert.AreEqual(new[] { "first", "second" }, names);
    }

    /// <summary>
    /// Verifies that the keys of inline tables enumerate in source order at every level, through
    /// <see cref="TomlElement.EnumerateObject" /> and through the keys of the <see cref="TomlObject" /> the same
    /// document parses into, for nested single-key inline tables and for an inline table whose keys are not sorted.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenTableIsInline_ShouldFollowSourceOrder()
    {
        const string nestedToml = "tbl={a={b=1}}\n";
        const string unsortedToml = "t = { c = 1, a = 2, b = 3 }\n";
        using var nested = TomlDocument.Parse(nestedToml);
        using var unsorted = TomlDocument.Parse(unsortedToml);
        TomlObject nestedNode = TomlNode.Parse(Encoding.UTF8.GetBytes(nestedToml))!.AsObject();
        TomlObject unsortedNode = TomlNode.Parse(Encoding.UTF8.GetBytes(unsortedToml))!.AsObject();

        TomlElement tbl = nested.RootElement.GetProperty("tbl");
        CollectionAssert.AreEqual(new[] { "tbl" }, nested.RootElement.EnumerateObject().Select(property => property.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "a" }, tbl.EnumerateObject().Select(property => property.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "b" }, tbl.GetProperty("a").EnumerateObject().Select(property => property.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "c", "a", "b" }, unsorted.RootElement.GetProperty("t").EnumerateObject().Select(property => property.Name).ToArray());

        CollectionAssert.AreEqual(new[] { "tbl" }, nestedNode.Keys.ToArray());
        CollectionAssert.AreEqual(new[] { "a" }, nestedNode["tbl"]!.AsObject().Keys.ToArray());
        CollectionAssert.AreEqual(new[] { "b" }, nestedNode["tbl"]!["a"]!.AsObject().Keys.ToArray());
        CollectionAssert.AreEqual(new[] { "c", "a", "b" }, unsortedNode["t"]!.AsObject().Keys.ToArray());
    }
}
