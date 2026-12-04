// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObjectTests.GetEnumerator.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Collections;

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies <see cref="TomlObject.GetEnumerator" />: insertion order across additions, replacements and removals, the
/// value read when the enumerator reaches a member, the failure once a member is added or removed or the table is
/// cleared, and the enumerator's state before its first member, after its last, after a failure and after disposal.
/// </summary>
public partial class TomlObjectTests
{
    /// <summary>
    /// Verifies that the members are enumerated in the order their names were first added, which a replacement keeps
    /// and a removal closes up, with each member's current value.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenMembersAreAddedReplacedAndRemoved_ShouldYieldThemInInsertionOrder()
    {
        TomlValue replacement = TomlValue.Create(20L);
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L, ["c"] = 3L, ["d"] = 4L };
        table["b"] = replacement;
        _ = table.Remove("a");
        table.Add("e", TomlValue.Create(5L));
        _ = table.Remove("d");
        table["a"] = 6L;

        CollectionAssert.AreEqual(new[] { "b", "c", "e", "a" }, table.Select(entry => entry.Key).ToArray());
        CollectionAssert.AreEqual(new[] { 20L, 3L, 5L, 6L }, table.Select(entry => entry.Value!.GetValue<long>()).ToArray());
        Assert.AreSame(replacement, table.First().Value);
    }

    /// <summary>
    /// Verifies that a value replaced during an enumeration, before the enumerator reaches it, is the value the
    /// enumerator yields, and that the replacement does not fail the enumeration.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenALaterValueIsReplacedDuringEnumeration_ShouldYieldTheNewValue()
    {
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L, ["c"] = 3L };
        TomlValue replacement = TomlValue.Create(30L);
        var values = new List<TomlNode?>();

        foreach (KeyValuePair<string, TomlNode?> entry in table)
        {
            values.Add(entry.Value);
            if (entry.Key == "a")
                table["c"] = replacement;
        }

        Assert.AreEqual(3, values.Count);
        Assert.AreSame(replacement, values[2]);
    }

    /// <summary>
    /// Verifies that adding a member, removing one or clearing the table during an enumeration fails the next move
    /// with the exception, and the message, an enumeration of a list fails with when the list changes.
    /// </summary>
    /// <param name="change">The change made after the first member: <c>add</c>, <c>set</c> (a new name), <c>remove</c>, or <c>clear</c>.</param>
    [TestMethod]
    [DataRow("add")]
    [DataRow("set")]
    [DataRow("remove")]
    [DataRow("clear")]
    public void GetEnumerator_WhenTheMembersChangeDuringEnumeration_ShouldThrowAsAListEnumeratorThrows(string change)
    {
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L };
        using IEnumerator<KeyValuePair<string, TomlNode?>> enumerator = table.GetEnumerator();
        Assert.IsTrue(enumerator.MoveNext());

        switch (change)
        {
            case "add":
                table.Add("c", TomlValue.Create(3L));
                break;

            case "set":
                table["c"] = 3L;
                break;

            case "remove":
                _ = table.Remove("b");
                break;

            default:
                table.Clear();
                break;
        }

        InvalidOperationException ex = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            _ = enumerator.MoveNext();
        });

        Assert.AreEqual(ListModifiedMessage(), ex.Message);
        Assert.IsFalse(enumerator.MoveNext());
    }

    /// <summary>
    /// Verifies that operations that leave the members as they are - removing an absent name, adding a name the table
    /// holds, or assigning a value over itself - do not fail an enumeration in progress.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenAnOperationLeavesTheMembersUnchanged_ShouldContinue()
    {
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L };
        var keys = new List<string>();

        foreach (KeyValuePair<string, TomlNode?> entry in table)
        {
            keys.Add(entry.Key);
            _ = table.Remove("absent");
            _ = Assert.ThrowsExactly<ArgumentException>(() =>
            {
                table.Add("a", TomlValue.Create(9L));
            });
            table[entry.Key] = entry.Value;
        }

        CollectionAssert.AreEqual(new[] { "a", "b" }, keys);
    }

    /// <summary>
    /// Verifies that the enumerator starts walking the members at its first move, so that a change made after it was
    /// created and before that move is enumerated rather than failing it.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenTheTableChangesBeforeTheFirstMove_ShouldEnumerateTheChangedTable()
    {
        var table = new TomlObject { ["a"] = 1L };
        using IEnumerator<KeyValuePair<string, TomlNode?>> enumerator = table.GetEnumerator();
        table.Add("b", TomlValue.Create(2L));

        var keys = new List<string>();
        while (enumerator.MoveNext())
            keys.Add(enumerator.Current.Key);

        CollectionAssert.AreEqual(new[] { "a", "b" }, keys);
    }

    /// <summary>
    /// Verifies the enumerator's current member: the default before the first move, each member in turn, and the last
    /// member once the end is reached, through both the generic and the non-generic <c>Current</c>, with further moves
    /// after the end reporting the end again.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenMovedPastEveryMember_ShouldReportCurrentAsAnIteratorDoes()
    {
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L };
        using IEnumerator<KeyValuePair<string, TomlNode?>> enumerator = table.GetEnumerator();
        IEnumerator untyped = enumerator;

        Assert.AreEqual(default, enumerator.Current);
        Assert.IsTrue(enumerator.MoveNext());
        Assert.AreEqual("a", enumerator.Current.Key);
        Assert.AreEqual("a", ((KeyValuePair<string, TomlNode?>)untyped.Current!).Key);
        Assert.IsTrue(enumerator.MoveNext());
        Assert.IsFalse(enumerator.MoveNext());
        Assert.AreEqual("b", enumerator.Current.Key);
        Assert.IsFalse(enumerator.MoveNext());
        Assert.AreEqual("b", enumerator.Current.Key);
    }

    /// <summary>
    /// Verifies that a disposed enumerator moves no further, whether it was disposed before its first move or during
    /// the enumeration.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenDisposed_ShouldMoveNoFurther()
    {
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L };

        IEnumerator<KeyValuePair<string, TomlNode?>> unstarted = table.GetEnumerator();
        unstarted.Dispose();
        bool movedAfterDisposeBeforeStart = unstarted.MoveNext();

        IEnumerator<KeyValuePair<string, TomlNode?>> started = table.GetEnumerator();
        Assert.IsTrue(started.MoveNext());
        started.Dispose();

        Assert.IsFalse(started.MoveNext());
        Assert.IsFalse(movedAfterDisposeBeforeStart);
    }

    /// <summary>
    /// Verifies that resetting the enumerator throws <see cref="NotSupportedException" />.
    /// </summary>
    [TestMethod]
    public void GetEnumerator_WhenReset_ShouldThrowNotSupportedException()
    {
        var table = new TomlObject { ["a"] = 1L };
        using IEnumerator<KeyValuePair<string, TomlNode?>> enumerator = table.GetEnumerator();

        _ = Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            enumerator.Reset();
        });
    }

    /// <summary>
    /// Returns the message an enumeration of a <see cref="List{T}" /> fails with when the list changes.
    /// </summary>
    /// <returns>The message.</returns>
    private static string ListModifiedMessage()
    {
        var list = new List<int> { 1, 2 };
        try
        {
            foreach (int item in list)
                list.Add(item);
        }
        catch (InvalidOperationException ex)
        {
            return ex.Message;
        }

        throw new AssertFailedException("A changed list did not fail its enumeration.");
    }
}
