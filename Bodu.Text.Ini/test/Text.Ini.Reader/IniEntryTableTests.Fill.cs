// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTableTests.Fill.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Ini.Reader;

public sealed partial class IniEntryTableTests
{
    /// <summary>
    /// Verifies that each edge document, under every duplicate policy, is normalized to the sections, keys and values the
    /// normalized document gives, in its order, or throws its exception, message, line and offset included.
    /// </summary>
    [TestMethod]
    public void Fill_WhenDocumentIsAnEdgeCase_ShouldNormalizeAsTheNormalizedDocumentDoes()
    {
        List<string> failures = CheckDocuments(s_documents.Select(static document => Encoding.UTF8.GetBytes(document)));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that seeded random documents, whose sections and keys repeat, under every duplicate policy, are normalized
    /// as the normalized document normalizes them.
    /// </summary>
    [TestMethod]
    public void Fill_WhenDocumentIsRandom_ShouldNormalizeAsTheNormalizedDocumentDoes()
    {
        List<string> failures = CheckDocuments(CreateRandomDocuments(300));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that an entry line of every shape, after each kind of line and followed by another entry or by itself,
    /// is normalized under every duplicate policy as the normalized document normalizes it, or throws its exception,
    /// message, line and offset included.
    /// </summary>
    [TestMethod]
    public void Fill_WhenEntryLinesTakeEveryShape_ShouldNormalizeAsTheNormalizedDocumentDoes()
    {
        List<string> failures = CheckDocuments(CreateEntryLineDocuments());

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that a document of more sections and keys than the storage a table keeps holds, so that the table grows
    /// and rehashes, is normalized as the normalized document normalizes it.
    /// </summary>
    [TestMethod]
    public void Fill_WhenDocumentHasManySectionsAndKeys_ShouldNormalizeAsTheNormalizedDocumentDoes()
    {
        var text = new StringBuilder();
        for (int i = 0; i < 3000; i++)
        {
            if (i % 7 == 0)
                text.Append("[section").Append(i % 600).Append("]\n");

            text.Append("key").Append(i % 1500).Append('=').Append(i).Append('\n');
        }

        List<string> failures = CheckDocuments([Encoding.UTF8.GetBytes(text.ToString())]);

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that many more seeded random documents are normalized as the normalized document normalizes them.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void Fill_WhenDocumentIsRandom_ForAWideSweep_ShouldNormalizeAsTheNormalizedDocumentDoes()
    {
        List<string> failures = CheckDocuments(CreateRandomDocuments(20_000));

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(12)));
    }

    /// <summary>
    /// Verifies that tables filled on many threads at once each normalize their own document, each thread keeping its
    /// own storage.
    /// </summary>
    [TestMethod]
    public void Fill_WhenTablesAreFilledOnManyThreads_ShouldNormalizeEachDocument()
    {
        List<byte[]> documents = CreateRandomDocuments(400);
        var options = new IniDocumentOptions();
        string[] expected = [.. documents.Select(document => DescribeDocument(document, options))];
        string[] actual = new string[documents.Count];

        Parallel.For(0, documents.Count, i => actual[i] = DescribeTable(documents[i], options));

        CollectionAssert.AreEqual(expected, actual);
    }

    /// <summary>
    /// Checks each document under every duplicate policy against the normalized document.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <returns>A description of each disagreement.</returns>
    private static List<string> CheckDocuments(IEnumerable<byte[]> documents)
    {
        var failures = new List<string>();
        foreach (byte[] document in documents)
        {
            foreach (IniDocumentOptions options in s_policies)
            {
                string expected = DescribeDocument(document, options);
                string actual = DescribeTable(document, options);
                if (!string.Equals(expected, actual, StringComparison.Ordinal))
                    failures.Add($"{Convert.ToHexString(document)} {options.DuplicateKeyBehavior} {options.DuplicateSectionBehavior}: {actual}, expected {expected}");
            }
        }

        return failures;
    }
}
