// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentReaderTests.ChildCount.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;
using Bodu.Text.Toml.Reader;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies <see cref="TomlDocumentReader.ChildCount" />, which a node parse reads to reserve a table's room before
/// it reads the table's members.
/// </summary>
public sealed partial class TomlDocumentReaderTests
{
    /// <summary>
    /// Verifies that on the start of every table and array of a document - the root, a header table, a table a dotted
    /// key or a header implies, an inline table, an array, an empty one of each, and an array of tables - the child
    /// count is the number of members or elements the reader goes on to read before the matching end, whether the
    /// reader owns its rows or walks a pooled parse's.
    /// </summary>
    /// <param name="pooled">Whether the reader walks a pooled parse's rows.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ChildCount_WhenTheReaderIsOnAContainerStart_ShouldReportItsMembers(bool pooled)
    {
        const string Toml =
            "a = 1\n" +
            "b.c.d = 2\n" +
            "b.c.e = 3\n" +
            "arr = [1, [2, 3], {x = 1, y = 2, z = 3}, []]\n" +
            "empty = {}\n" +
            "[t]\n" +
            "k = 1\n" +
            "[t.u.v]\n" +
            "w = 1\n" +
            "[[list]]\n" +
            "p = 1\n" +
            "q = 2\n" +
            "[[list]]\n" +
            "[[list]]\n" +
            "r = 3\n";

        var reader = new TomlDocumentReader(Encoding.UTF8.GetBytes(Toml), default, recordKeyOffsets: false, pooled);
        try
        {
            Assert.IsTrue(reader.Read());
            Assert.AreEqual(15, CheckChildCounts(ref reader));
        }
        finally
        {
            reader.Release();
        }
    }

    /// <summary>
    /// Reads the container whose start token the reader is on to its end, asserting that it and each container in it
    /// hold the number of members or elements their child counts report.
    /// </summary>
    /// <param name="reader">The reader, on a <see cref="TomlTokenType.StartTable" /> or <see cref="TomlTokenType.StartArray" /> token.</param>
    /// <returns>The number of containers read, this one included.</returns>
    private static int CheckChildCounts(ref TomlDocumentReader reader)
    {
        bool table = reader.TokenType == TomlTokenType.StartTable;
        int expected = reader.ChildCount;
        int read = 0;
        int containers = 1;
        while (reader.Read() && reader.TokenType is not (TomlTokenType.EndTable or TomlTokenType.EndArray))
        {
            if (table)
            {
                Assert.AreEqual(TomlTokenType.PropertyName, reader.TokenType);
                Assert.IsTrue(reader.Read());
            }

            read++;
            if (reader.TokenType is TomlTokenType.StartTable or TomlTokenType.StartArray)
                containers += CheckChildCounts(ref reader);
        }

        Assert.AreEqual(expected, read);
        return containers;
    }
}
