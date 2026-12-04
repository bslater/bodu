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
/// and kept when little of it is unused, or taken from the reader made before it on the same thread when that reader's
/// buffer fits; a small document's rows, and those of a document that outgrows that buffer, are written into rented
/// buffers and moved to an array of exactly their number.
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
    /// Verifies that a reader takes the row buffer allocated for the reader made before it on the same thread when that
    /// reader has read to the end and the buffer fits its document, and that a copy of the earlier reader, read
    /// afterwards, reads its rows into a buffer of its own.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenThePreviousReaderOnTheThreadReadToTheEndAndItsRowBufferFits_ShouldTakeIt()
    {
        byte[] first = BuildSequence(20000, flow: false);
        byte[] second = BuildSequence(20000, flow: false);

        var firstReader = new Utf8YamlReader(first);
        Utf8YamlReader copy = firstReader;
        YamlReaderRow[] rows = firstReader.Rows;
        while (firstReader.Read())
        {
        }

        var secondReader = new Utf8YamlReader(second);

        Assert.AreSame(rows, secondReader.Rows);
        Assert.IsTrue(copy.Read());
        Assert.AreEqual(YamlTokenType.StartSequence, copy.TokenType);
        Assert.AreNotSame(rows, copy.Rows);
    }

    /// <summary>
    /// Verifies that a reader leaves the row buffer of the reader made before it on the same thread while that reader
    /// has not read to the end, so that readers read in step never read their sources again.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenThePreviousReaderHasNotReadToTheEnd_ShouldLeaveItsRows()
    {
        byte[] first = BuildSequence(20000, flow: false);
        byte[] second = BuildSequence(20000, flow: false);

        var firstReader = new Utf8YamlReader(first);
        YamlReaderRow[] rows = firstReader.Rows;
        for (int i = 0; i < 100; i++)
            Assert.IsTrue(firstReader.Read());

        var secondReader = new Utf8YamlReader(second);

        Assert.AreNotSame(rows, secondReader.Rows);
        Assert.AreSame(rows, firstReader.Rows);
    }

    /// <summary>
    /// Verifies that a reader takes the row buffer of the reader made before it on the same thread for the documents the
    /// successive-reader tests read, so that those tests read the earlier reader's source again.
    /// </summary>
    /// <param name="rich">Whether the documents hold quoted scalars, anchors, aliases and tags.</param>
    [TestMethod]
    [DataRow(false, DisplayName = "documents in the simple block form")]
    [DataRow(true, DisplayName = "documents with quoted scalars, anchors, aliases and tags")]
    public void Ctor_WhenThePreviousReaderReadASuccessiveReaderDocument_ShouldTakeItsRows(bool rich)
    {
        byte[] first = BuildSuccessiveDocument(SuccessiveReaderItems, 1, rich);
        byte[] second = BuildSuccessiveDocument(SuccessiveReaderItems, 2, rich);

        var firstReader = new Utf8YamlReader(first);
        YamlReaderRow[] rows = firstReader.Rows;
        _ = ReadTokens(ref firstReader, int.MaxValue);
        var secondReader = new Utf8YamlReader(second);

        Assert.AreSame(rows, secondReader.Rows);
    }

    /// <summary>
    /// Verifies that a reader does not take the row buffer of the reader made before it on the same thread when a
    /// document views that reader's store.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenADocumentViewsThePreviousReadersStore_ShouldNotTakeItsRows()
    {
        byte[] first = BuildSequence(20000, flow: false);
        byte[] second = BuildSequence(20000, flow: false);

        var firstReader = new Utf8YamlReader(first);
        YamlReaderRow[] rows = firstReader.Rows;
        Assert.IsTrue(firstReader.Read());
        Document.YamlDocument document = Document.YamlDocument.ParseValue(ref firstReader);
        Assert.IsFalse(firstReader.Read());
        var secondReader = new Utf8YamlReader(second);

        Assert.AreNotSame(rows, secondReader.Rows);
        Assert.AreEqual(20000, document.RootElement.GetSequenceLength());
    }

    /// <summary>
    /// Verifies that a reader leaves the row buffer of the reader made before it on the same thread when the buffer
    /// holds more than an eighth more rows than its own document is estimated to need.
    /// </summary>
    [TestMethod]
    public void Ctor_WhenThePreviousReadersRowBufferIsTooLong_ShouldLeaveIt()
    {
        byte[] first = BuildSequence(23000, flow: false);
        byte[] second = BuildSequence(20000, flow: false);

        var firstReader = new Utf8YamlReader(first);
        YamlReaderRow[] rows = firstReader.Rows;
        _ = ReadTokens(ref firstReader, int.MaxValue);
        var secondReader = new Utf8YamlReader(second);

        Assert.AreNotSame(rows, secondReader.Rows);
        Assert.AreSame(rows, firstReader.Rows);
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
