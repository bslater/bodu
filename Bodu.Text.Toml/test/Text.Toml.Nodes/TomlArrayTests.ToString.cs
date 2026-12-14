// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlArrayTests.ToString.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Toml.Nodes;

/// <summary>
/// Verifies <see cref="TomlArray.ToString" />, which renders an array in the inline form it takes as a value, although
/// an array cannot be the root of a TOML document (bslater/bodu#1417).
/// </summary>
public partial class TomlArrayTests
{
    /// <summary>
    /// Verifies that an array of scalars of every kind it may mix renders as its inline array, each element in its TOML
    /// form, rather than throwing because an array cannot be a document's root.
    /// </summary>
    [TestMethod]
    public void ToString_WhenArrayHoldsScalars_ShouldReturnItsInlineArrayText()
    {
        var array = new TomlArray(1, "x", true, 1.5);

        Assert.AreEqual("[1, \"x\", true, 1.5]", array.ToString());
    }

    /// <summary>
    /// Verifies that an empty array renders as an empty pair of brackets.
    /// </summary>
    [TestMethod]
    public void ToString_WhenArrayIsEmpty_ShouldReturnEmptyBrackets()
    {
        var array = new TomlArray();

        Assert.AreEqual("[]", array.ToString());
    }

    /// <summary>
    /// Verifies that an array whose elements are tables renders them as inline tables, since the array is rendered as
    /// a value and has no key to give an array-of-tables header.
    /// </summary>
    [TestMethod]
    public void ToString_WhenArrayHoldsTables_ShouldWriteThemAsInlineTables()
    {
        var array = new TomlArray(new TomlObject { ["a"] = 1, ["b"] = "two" }, new TomlObject());

        Assert.AreEqual("[{ a = 1, b = \"two\" }, {}]", array.ToString());
    }

    /// <summary>
    /// Verifies that an array that is a member's value, nested arrays and an inline table included, renders as the
    /// text the document writes for it after the member's key.
    /// </summary>
    [TestMethod]
    public void ToString_WhenArrayIsAMemberValue_ShouldMatchTheTextTheDocumentWritesAfterItsKey()
    {
        var array = new TomlArray(1, new TomlArray("x", new TomlArray()), new TomlObject { ["k"] = false });
        var root = new TomlObject { ["a"] = array };

        string document = root.ToString();

        Assert.IsTrue(document.StartsWith("a = ", StringComparison.Ordinal), document);
        Assert.IsTrue(document.EndsWith('\n'), document);
        Assert.AreEqual(document[4..^1], array.ToString());
    }

    /// <summary>
    /// Verifies that an array holding a <see langword="null" /> entry, here inside a nested array, throws
    /// <see cref="TomlSerializationException" />, as its documentation states, because the entry has no TOML
    /// representation (bslater/bodu#1419).
    /// </summary>
    [TestMethod]
    public void ToString_WhenArrayHoldsNullEntry_ShouldThrowTomlSerializationException()
    {
        var inner = new TomlArray();
        inner.Add(null);
        var array = new TomlArray(1, inner);

        _ = Assert.ThrowsExactly<TomlSerializationException>(() =>
        {
            _ = array.ToString();
        });
    }

    /// <summary>
    /// Verifies that an array holding a string with an unpaired surrogate throws <see cref="ArgumentException" />, as
    /// its documentation states, because the string has no UTF-8 encoding.
    /// </summary>
    [TestMethod]
    public void ToString_WhenStringHoldsUnpairedSurrogate_ShouldThrowArgumentException()
    {
        var array = new TomlArray("bad\uD800");

        _ = Assert.ThrowsExactly<ArgumentException>(() =>
        {
            _ = array.ToString();
        });
    }
}
