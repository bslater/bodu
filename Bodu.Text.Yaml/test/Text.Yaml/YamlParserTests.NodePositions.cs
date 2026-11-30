// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlParserTests.NodePositions.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the positions the parse records for the nodes of documents in the simple block form, as a failure to bind
/// a node reports them: the line, column, offset and path of the scalar, sequence or mapping where it begins.
/// </summary>
public partial class YamlParserTests
{
    /// <summary>
    /// Verifies that a scalar, sequence or mapping that cannot bind to a mapping's integer member is reported where the
    /// node begins: a scalar at its first byte after any spaces, and a sequence or mapping at its first entry, on the
    /// line after its key, including a sequence at the key's own column.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    /// <param name="line">The expected one-based line.</param>
    /// <param name="column">The expected one-based column.</param>
    /// <param name="offset">The expected zero-based byte offset.</param>
    /// <param name="path">The expected path of the failing member.</param>
    [TestMethod]
    [DataRow("A: x\n", 1, 4, 3, "A")]
    [DataRow("B: 1\nA:  yes\n", 2, 5, 9, "A")]
    [DataRow("A:\n  b: 1\n", 2, 3, 5, "A")]
    [DataRow("A:\n- 1\n", 2, 1, 3, "A")]
    public void ParseDocument_WhenAMappingValueFailsToBind_ShouldReportWhereTheNodeBegins(string document, int line, int column, int offset, string path)
    {
        var exception = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<PositionPair>(document);
        });

        Assert.AreEqual(line, exception.LineNumber);
        Assert.AreEqual(column, exception.ColumnNumber);
        Assert.AreEqual(offset, exception.Offset);
        Assert.AreEqual(path, exception.Path);
    }

    /// <summary>
    /// Verifies that a nested node that cannot bind is reported where it begins: an entry of a nested mapping, an item
    /// of a sequence indented under its key or at the key's column, an item that is a mapping on the dash's line, and a
    /// scalar after blank lines and spaces.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    /// <param name="line">The expected one-based line.</param>
    /// <param name="column">The expected one-based column.</param>
    /// <param name="offset">The expected zero-based byte offset.</param>
    /// <param name="path">The expected path of the failing member.</param>
    [TestMethod]
    [DataRow("X:\n  A: 1\n  B: q\n", 3, 6, 15, "X.B")]
    [DataRow("Items:\n  - 1\n  - a: 1\n", 3, 5, 17, "Items[1]")]
    [DataRow("X:\n  A: 1\n  B: 2\nItems: z\n", 4, 8, 24, "Items")]
    [DataRow("Items:\n- 1\n- x\n", 3, 3, 13, "Items[1]")]
    [DataRow("X:\n  A: 1\n\n\n  B:    w   \n", 5, 9, 20, "X.B")]
    [DataRow("X: 5\n", 1, 4, 3, "X")]
    public void ParseDocument_WhenANestedNodeFailsToBind_ShouldReportWhereTheNodeBegins(string document, int line, int column, int offset, string path)
    {
        var exception = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<PositionOuter>(document);
        });

        Assert.AreEqual(line, exception.LineNumber);
        Assert.AreEqual(column, exception.ColumnNumber);
        Assert.AreEqual(offset, exception.Offset);
        Assert.AreEqual(path, exception.Path);
    }

    /// <summary>
    /// Verifies that a node of a sequence's item that cannot bind is reported where it begins: an entry of a mapping
    /// on the lines after a lone dash, or on the dash's own line, and a scalar item where a mapping is expected.
    /// </summary>
    /// <param name="document">The document, with <c>\n</c> for each line feed.</param>
    /// <param name="line">The expected one-based line.</param>
    /// <param name="column">The expected one-based column.</param>
    /// <param name="offset">The expected zero-based byte offset.</param>
    /// <param name="path">The expected path of the failing member.</param>
    [TestMethod]
    [DataRow("-\n  A: q\n", 2, 6, 7, "[0].A")]
    [DataRow("- A: 1\n  B: q\n", 2, 6, 12, "[0].B")]
    [DataRow("- B: 2\n-\n    A: 1\n    B: r\n", 4, 8, 25, "[1].B")]
    [DataRow("- 5\n- x\n", 1, 3, 2, "[0]")]
    public void ParseDocument_WhenAnItemNodeFailsToBind_ShouldReportWhereTheNodeBegins(string document, int line, int column, int offset, string path)
    {
        var exception = Assert.ThrowsExactly<YamlSerializationException>(() =>
        {
            _ = YamlSerializer.Deserialize<List<PositionPair>>(document);
        });

        Assert.AreEqual(line, exception.LineNumber);
        Assert.AreEqual(column, exception.ColumnNumber);
        Assert.AreEqual(offset, exception.Offset);
        Assert.AreEqual(path, exception.Path);
    }
}
