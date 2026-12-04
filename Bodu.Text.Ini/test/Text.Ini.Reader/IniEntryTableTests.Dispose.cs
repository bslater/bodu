// ---------------------------------------------------------------------------------------------------------------
// <copyright file="IniEntryTableTests.Dispose.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Text;

namespace Bodu.Text.Ini.Reader;

public sealed partial class IniEntryTableTests
{
    /// <summary>
    /// Verifies that a table made after another was disposed, on the same thread and so over the storage it kept,
    /// normalizes its own document alone, with nothing left of the first.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenATableIsMadeAfterAnother_ShouldLeaveNothingForTheNext()
    {
        var options = new IniDocumentOptions();
        byte[] large = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 300).Select(static i => $"[s{i % 40}]\nk{i}=v{i}\n")));
        byte[] small = "a=1\n[s1]\nk=2\n"u8.ToArray();

        string first = DescribeTable(large, options);
        string second = DescribeTable(small, options);

        Assert.AreEqual(DescribeDocument(large, options), first);
        Assert.AreEqual(DescribeDocument(small, options), second);
    }

    /// <summary>
    /// Verifies that a table made and disposed while another is in use, as a deserialization run from a callback makes
    /// one, leaves the first table's sections, keys and values as they were, on a thread that already holds the storage
    /// a table keeps.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenTablesAreNested_ShouldLeaveTheOuterTableIntact()
    {
        var options = new IniDocumentOptions();
        byte[] outer = "g=1\n[a]\nx=1\ny=2\n[b]\nz=3\n"u8.ToArray();
        byte[] inner = "[c]\nq=9\nr=8\ns=7\nt=6\n"u8.ToArray();
        _ = DescribeTable(outer, options);

        var table = new IniEntryTable(outer);
        string before;
        string after;
        string nested;
        try
        {
            table.Fill(options);
            before = DescribeFilled(ref table);
            nested = DescribeTable(inner, options);
            after = DescribeFilled(ref table);
        }
        finally
        {
            table.Dispose();
        }

        Assert.AreEqual(DescribeDocument(outer, options), before);
        Assert.AreEqual(before, after);
        Assert.AreEqual(DescribeDocument(inner, options), nested);
    }

    /// <summary>
    /// Verifies that a table that grew beyond the storage a thread keeps, in entries, sections and both sets of buckets,
    /// leaves the next tables on the thread, small and large, to normalize their own documents alone.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenATableGrewBeyondWhatAThreadKeeps_ShouldLeaveTheNextTablesIntact()
    {
        var options = new IniDocumentOptions();
        byte[] huge = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 3000).Select(static i => $"[s{i % 700}]\nk{i}=v{i}\n")));
        byte[] small = "a=1\n[s1]\nk=2\n"u8.ToArray();
        byte[] keysOnly = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 1500).Select(static i => $"g{i}={i}\n")));
        byte[] medium = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 200).Select(static i => $"[t{i % 30}]\nk{i}=v{i}\n")));

        string[] described = [DescribeTable(huge, options), DescribeTable(small, options), DescribeTable(keysOnly, options), DescribeTable(medium, options), DescribeTable(small, options)];

        Assert.AreEqual(DescribeDocument(huge, options), described[0]);
        Assert.AreEqual(DescribeDocument(small, options), described[1]);
        Assert.AreEqual(DescribeDocument(keysOnly, options), described[2]);
        Assert.AreEqual(DescribeDocument(medium, options), described[3]);
        Assert.AreEqual(DescribeDocument(small, options), described[4]);
    }

    /// <summary>
    /// Verifies that a table whose fill threw leaves the next table on the thread to normalize its document alone.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenTheFillThrew_ShouldLeaveTheNextTableIntact()
    {
        var disallowed = new IniDocumentOptions { DuplicateKeyBehavior = IniDuplicateKeyBehavior.Disallowed };
        byte[] duplicate = "a=1\nb=2\na=3\n"u8.ToArray();
        byte[] plain = "c=4\n"u8.ToArray();

        string failed = DescribeTable(duplicate, disallowed);
        string next = DescribeTable(plain, disallowed);

        Assert.IsTrue(failed.StartsWith(nameof(IniFormatException), StringComparison.Ordinal), failed);
        Assert.AreEqual(DescribeDocument(plain, disallowed), next);
    }
}
