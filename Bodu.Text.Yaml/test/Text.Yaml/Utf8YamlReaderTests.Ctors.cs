// ---------------------------------------------------------------------------------------------------------------
// <copyright file="Utf8YamlReaderTests.Ctors.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Yaml.Reader;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies the public <see cref="Utf8YamlReader" /> constructors, which parse a copy of the source into rows the
/// reader owns: a large document's rows are written into a buffer allocated for them, sized by the lines of the source,
/// and kept when little of it is unused; a small document's rows, and those of a document that outgrows that buffer,
/// are written into rented buffers and moved to an array of exactly their number.
/// </summary>
public partial class Utf8YamlReaderTests
{
    /// <summary>
    /// Verifies that a reader reads every token of a sequence whose rows fall either side of the length from which the
    /// buffer is allocated for them, written one entry a line or on one line, which outgrows the buffer.
    /// </summary>
    /// <param name="items">The number of entries in the sequence.</param>
    /// <param name="flow">Whether the sequence is written in flow style on one line.</param>
    [TestMethod]
    [DataRow(1800, false, DisplayName = "a block sequence whose rows are rented")]
    [DataRow(2047, false, DisplayName = "a block sequence just long enough for an allocated buffer")]
    [DataRow(20000, false, DisplayName = "a long block sequence")]
    [DataRow(2000, true, DisplayName = "a flow sequence whose rows are rented")]
    [DataRow(50000, true, DisplayName = "a long flow sequence, which outgrows its allocated buffer")]
    public void Ctor_WhenADocumentHasRowsEitherSideOfTheAllocatedBuffer_ShouldReadEveryToken(int items, bool flow)
    {
        var reader = new Utf8YamlReader(BuildSequence(items, flow));

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(YamlTokenType.StartSequence, reader.TokenType);
        for (int i = 0; i < items; i++)
        {
            Assert.IsTrue(reader.Read(), "entry " + i.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(YamlTokenType.String, reader.TokenType);
            Assert.AreEqual("v" + i.ToString(CultureInfo.InvariantCulture), reader.GetString());
        }

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(YamlTokenType.EndSequence, reader.TokenType);
        Assert.IsFalse(reader.Read());
    }

    /// <summary>
    /// Verifies that a reader keeps a large document's rows in the buffer allocated for them, of which at most a quarter
    /// is unused, and holds the rows of a small document, and of one that outgrew that buffer, in an array of exactly
    /// their number.
    /// </summary>
    /// <param name="items">The number of entries in the sequence.</param>
    /// <param name="flow">Whether the sequence is written in flow style on one line.</param>
    /// <param name="kept">Whether the rows are expected in the allocated buffer rather than an exact array.</param>
    [TestMethod]
    [DataRow(1800, false, false, DisplayName = "a block sequence whose rows are rented")]
    [DataRow(2047, false, true, DisplayName = "a block sequence just long enough for an allocated buffer")]
    [DataRow(20000, false, true, DisplayName = "a long block sequence")]
    [DataRow(2000, true, false, DisplayName = "a flow sequence whose rows are rented")]
    [DataRow(50000, true, false, DisplayName = "a long flow sequence, which outgrows its allocated buffer")]
    public void Ctor_WhenADocumentHasManyRows_ShouldHoldThemWithAtMostAQuarterUnused(int items, bool flow, bool kept)
    {
        int rows = items + 1;

        var reader = new Utf8YamlReader(BuildSequence(items, flow));

        int length = reader.Rows.Length;
        if (kept)
        {
            Assert.IsGreaterThan(rows, length, "The rows were moved out of the buffer allocated for them.");
            Assert.IsLessThanOrEqualTo(length / 4, length - rows, "More than a quarter of the kept buffer is unused.");
        }
        else
        {
            Assert.AreEqual(rows, length);
        }
    }

    /// <summary>
    /// Builds a sequence of plain scalars <c>v0</c>, <c>v1</c>, and so on, one entry a line or in flow style on one line.
    /// </summary>
    /// <param name="items">The number of entries.</param>
    /// <param name="flow">Whether the sequence is written in flow style on one line.</param>
    /// <returns>The UTF-8 YAML bytes.</returns>
    private static byte[] BuildSequence(int items, bool flow)
    {
        var yaml = new StringBuilder(flow ? "[" : string.Empty);
        for (int i = 0; i < items; i++)
        {
            string entry = "v" + i.ToString(CultureInfo.InvariantCulture);
            if (flow)
                yaml.Append(i == 0 ? string.Empty : ", ").Append(entry);
            else
                yaml.Append("- ").Append(entry).Append('\n');
        }

        if (flow)
            yaml.Append("]\n");

        return Encoding.UTF8.GetBytes(yaml.ToString());
    }
}
