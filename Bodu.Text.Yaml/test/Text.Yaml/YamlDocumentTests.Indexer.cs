// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.Indexer.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using Bodu.Test.Assertions;
using Bodu.Text.Yaml.Document;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the positional indexer of <see cref="YamlElement" />.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>
    /// Verifies that the positional indexer returns the element at each position of a sequence.
    /// </summary>
    [TestMethod]
    public void Indexer_WhenIndexIsInRange_ShouldReturnTheElementAtThatPosition()
    {
        using var doc = YamlDocument.Parse("- a\n- b\n");
        YamlElement sequence = doc.RootElement;

        Assert.AreEqual("a", sequence[0].GetString());
        Assert.AreEqual("b", sequence[1].GetString());
    }

    /// <summary>
    /// Verifies that the positional indexer throws <see cref="ArgumentOutOfRangeException" /> when the index is
    /// negative, reporting the indexer's <c>index</c> parameter name.
    /// </summary>
    [TestMethod]
    public void Indexer_WhenIndexIsNegative_ShouldThrowArgumentOutOfRangeException()
    {
        using var doc = YamlDocument.Parse("- a\n");
        YamlElement sequence = doc.RootElement;

        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentOutOfRangeException>(() =>
        {
            _ = sequence[-1];
        }, "index");
    }

    /// <summary>
    /// Verifies that the positional indexer throws <see cref="ArgumentOutOfRangeException" /> when the index is past
    /// the last element, reporting the indexer's <c>index</c> parameter name.
    /// </summary>
    [TestMethod]
    public void Indexer_WhenIndexIsPastTheLastElement_ShouldThrowArgumentOutOfRangeException()
    {
        using var doc = YamlDocument.Parse("- a\n");
        YamlElement sequence = doc.RootElement;

        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentOutOfRangeException>(() =>
        {
            _ = sequence[1];
        }, "index");
    }

    /// <summary>
    /// Verifies that the positional indexer of an alias to a sequence reports the indexer's <c>index</c> parameter
    /// name when the index is past the last element of the sequence the alias names.
    /// </summary>
    [TestMethod]
    public void Indexer_WhenAliasedSequenceIndexIsPastTheLastElement_ShouldThrowArgumentOutOfRangeException()
    {
        using var doc = YamlDocument.Parse("a: &s\n  - x\nb: *s\n");
        YamlElement alias = doc.RootElement.GetProperty("b");

        _ = ExceptionAssert.ThrowsExactlyWithParamName<ArgumentOutOfRangeException>(() =>
        {
            _ = alias[1];
        }, "index");
    }
}
