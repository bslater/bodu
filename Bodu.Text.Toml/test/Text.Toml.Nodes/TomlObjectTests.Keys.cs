// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlObjectTests.Keys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies that <see cref="TomlObject.Keys" /> is a read-only view of the table's keys in insertion order, which
/// reflects later changes to the table, as <see cref="Dictionary{TKey, TValue}.Keys" /> does.
/// </summary>
public partial class TomlObjectTests
{
    /// <summary>
    /// Verifies that <see cref="TomlObject.Keys" /> lists the keys in the order they were added.
    /// </summary>
    [TestMethod]
    public void Keys_WhenAccessed_ShouldListKeysInInsertionOrder()
    {
        var table = new TomlObject();
        table["b"] = 2L;
        table["a"] = 1L;
        table.Add("c", TomlValue.Create(3L));

        CollectionAssert.AreEqual(new[] { "b", "a", "c" }, table.Keys.ToArray());
    }

    /// <summary>
    /// Verifies that a <see cref="TomlObject.Keys" /> collection taken before a key is added lists the added key, at
    /// the end.
    /// </summary>
    [TestMethod]
    public void Keys_WhenKeyAddedAfterAccess_ShouldListTheAddedKey()
    {
        var table = new TomlObject { ["b"] = 2L, ["a"] = 1L };
        ICollection<string> keys = table.Keys;

        table["c"] = 3L;

        Assert.AreEqual(3, keys.Count);
        CollectionAssert.AreEqual(new[] { "b", "a", "c" }, keys.ToArray());
    }

    /// <summary>
    /// Verifies that a <see cref="TomlObject.Keys" /> collection taken before a key is removed no longer lists it, and
    /// keeps the order of the keys that remain.
    /// </summary>
    [TestMethod]
    public void Keys_WhenKeyRemovedAfterAccess_ShouldNoLongerListTheRemovedKey()
    {
        var table = new TomlObject { ["b"] = 2L, ["a"] = 1L, ["c"] = 3L };
        ICollection<string> keys = table.Keys;

        Assert.IsTrue(table.Remove("a"));

        Assert.AreEqual(2, keys.Count);
        Assert.IsFalse(keys.Contains("a"));
        CollectionAssert.AreEqual(new[] { "b", "c" }, keys.ToArray());
    }

    /// <summary>
    /// Verifies that a <see cref="TomlObject.Keys" /> collection taken before the table is cleared is empty after it.
    /// </summary>
    [TestMethod]
    public void Keys_WhenTableClearedAfterAccess_ShouldBeEmpty()
    {
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L };
        ICollection<string> keys = table.Keys;

        table.Clear();

        Assert.AreEqual(0, keys.Count);
    }

    /// <summary>
    /// Verifies that replacing the value of an existing key leaves a <see cref="TomlObject.Keys" /> collection taken
    /// earlier unchanged, with the key in its original position.
    /// </summary>
    [TestMethod]
    public void Keys_WhenValueReplacedAfterAccess_ShouldKeepTheKeyInPlace()
    {
        var table = new TomlObject { ["b"] = 2L, ["a"] = 1L };
        ICollection<string> keys = table.Keys;

        table["b"] = 20L;

        CollectionAssert.AreEqual(new[] { "b", "a" }, keys.ToArray());
    }

    /// <summary>
    /// Verifies that <see cref="TomlObject.Keys" /> is read-only: it reports <see cref="ICollection{T}.IsReadOnly" />,
    /// and adding a key through it throws <see cref="NotSupportedException" /> and leaves the table unchanged.
    /// </summary>
    [TestMethod]
    public void Keys_WhenAddedTo_ShouldThrowNotSupportedException()
    {
        var table = new TomlObject { ["a"] = 1L };
        ICollection<string> keys = table.Keys;

        Assert.IsTrue(keys.IsReadOnly);
        Assert.ThrowsExactly<NotSupportedException>(() =>
        {
            keys.Add("b");
        });

        Assert.AreEqual(1, table.Count);
        Assert.IsFalse(table.ContainsKey("b"));
    }

    /// <summary>
    /// Verifies that changing the table while a <see cref="TomlObject.Keys" /> collection is enumerated throws
    /// <see cref="InvalidOperationException" /> from the enumeration, as enumerating the table's pairs does.
    /// </summary>
    [TestMethod]
    public void Keys_WhenTableChangedDuringEnumeration_ShouldThrowInvalidOperationException()
    {
        var table = new TomlObject { ["a"] = 1L, ["b"] = 2L };

        Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            foreach (string key in table.Keys)
                table["c" + key] = 3L;
        });
    }
}
