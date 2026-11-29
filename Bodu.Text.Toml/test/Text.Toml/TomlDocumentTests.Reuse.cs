// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentTests.Reuse.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Document;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies the contract of a <see cref="TomlDocument" /> whose row store is rented from the shared pools: the buffers
/// go back once, when the document is disposed, so a document never sees another's rows, whether parses follow one
/// another, fail part of the way through, or run on many threads at once.
/// </summary>
public partial class TomlDocumentTests
{
    /// <summary>
    /// The number of tables in the documents whose rows, four per table, come from a size of buffer other tests seldom
    /// rent: over 32,768 rows, so that the store grows into the shared pool's buffers of 65,536.
    /// </summary>
    private const int LargeCount = 9_000;

    /// <summary>
    /// Verifies that a document parsed after another was disposed, which rents the buffers the first returned, reads
    /// its own values, while the disposed document throws.
    /// </summary>
    [TestMethod]
    public void Parse_WhenAnEarlierDocumentReturnedItsBuffers_ShouldReadItsOwnValues()
    {
        var first = TomlDocument.Parse(NumberedDocument("first", 300));
        TomlElement stale = first.RootElement.GetProperty("first");
        first.Dispose();

        using var second = TomlDocument.Parse(NumberedDocument("second", 300));

        AssertNumbered(second, "second", 300);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = stale.GetArrayLength();
        });
    }

    /// <summary>
    /// Verifies that disposing a document twice returns its buffers to the pools once, so the two documents parsed next,
    /// both held at once, rent different buffers and each read their own values.
    /// </summary>
    /// <remarks>
    /// The documents are large enough that their rows come from a size of buffer other tests seldom rent, so the pool
    /// has room for a buffer returned twice, which would then be rented by both documents.
    /// </remarks>
    [TestMethod]
    public void Dispose_WhenCalledTwice_ShouldReturnTheBuffersOnce()
    {
        var disposed = TomlDocument.Parse(NumberedDocument("old", LargeCount));
        disposed.Dispose();
        disposed.Dispose();

        using var first = TomlDocument.Parse(NumberedDocument("first", LargeCount));
        using var second = TomlDocument.Parse(NumberedDocument("second", LargeCount));

        AssertNumbered(first, "first", LargeCount);
        AssertNumbered(second, "second", LargeCount);
    }

    /// <summary>
    /// Verifies that a document disposed by many threads at once returns its buffers once: every one of those threads
    /// then parses and holds a document of its own, and each reads its own values.
    /// </summary>
    /// <remarks>
    /// The disposed document's rows come from a size of buffer other tests seldom rent, as in
    /// <see cref="Dispose_WhenCalledTwice_ShouldReturnTheBuffersOnce" />.
    /// </remarks>
    [TestMethod]
    public void Dispose_WhenCalledFromManyThreadsAtOnce_ShouldReturnTheBuffersOnce()
    {
        const int Threads = 8;
        var document = TomlDocument.Parse(NumberedDocument("shared", LargeCount));
        using var start = new Barrier(Threads);
        using var parsed = new Barrier(Threads);
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Thread[] threads = Enumerable.Range(0, Threads).Select(t => new Thread(() =>
        {
            start.SignalAndWait();
            document.Dispose();
            string name = "thread" + t.ToString(CultureInfo.InvariantCulture);
            using var own = TomlDocument.Parse(NumberedDocument(name, LargeCount));
            parsed.SignalAndWait();
            try
            {
                AssertNumbered(own, name, LargeCount);
            }
            catch (AssertFailedException exception)
            {
                failures.Add(exception.Message);
            }
        })).ToArray();

        foreach (Thread thread in threads)
            thread.Start();

        foreach (Thread thread in threads)
            thread.Join();

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    /// <summary>
    /// Verifies that many threads parsing, reading and disposing documents at once each read exactly their own
    /// documents.
    /// </summary>
    [TestMethod]
    public void Parse_WhenManyThreadsParseAtOnce_ShouldGiveEachItsOwnDocument()
    {
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();

        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            string name = "doc" + i.ToString(CultureInfo.InvariantCulture);
            int count = 50 + (i % 7 * 40);
            try
            {
                using var document = TomlDocument.Parse(NumberedDocument(name, count));
                AssertNumbered(document, name, count);
            }
            catch (AssertFailedException exception)
            {
                failures.Add(exception.Message);
            }
        });

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    /// <summary>
    /// Verifies that a parse that fails once it has rented and filled its buffers throws as before, and that the next
    /// parse on the thread reads its own document, none of the failed parse's keys or values among it.
    /// </summary>
    [TestMethod]
    public void Parse_WhenAParseFailsMidway_ShouldLeaveTheNextParseIntact()
    {
        string broken = NumberedDocument("broken", 500) + "[broken]\n";

        TomlFormatException ex = Assert.ThrowsExactly<TomlFormatException>(() =>
        {
            _ = TomlDocument.Parse(broken);
        });

        Assert.AreEqual(TomlResourceStrings.Format_Invalid_TomlDuplicateTable, ex.Message);
        using var next = TomlDocument.Parse("small = 1\n");
        Assert.AreEqual(1, next.RootElement.EnumerateObject().Count());
        Assert.AreEqual(1L, next.RootElement.GetProperty("small").GetInt64());
        Assert.IsFalse(next.RootElement.TryGetProperty("broken", out _));
    }

    /// <summary>
    /// Builds a document whose array <paramref name="name" /> holds the numbers below <paramref name="count" />, each in
    /// a table of a value, a string and a key spelled with escapes, so that the document holds every kind of row.
    /// </summary>
    /// <param name="name">The name of the array, which tells documents apart.</param>
    /// <param name="count">The number of tables in the array.</param>
    /// <returns>The TOML text.</returns>
    private static string NumberedDocument(string name, int count)
    {
        var toml = new StringBuilder();
        for (int i = 0; i < count; i++)
            toml.Append("[[").Append(name).Append("]]\nn = ").Append(i).Append("\ns = \"").Append(name).Append(i).Append("\"\n\"e\\u00e9\" = ").Append(i * 2).Append('\n');

        return toml.ToString();
    }

    /// <summary>
    /// Asserts that a document holds exactly what <see cref="NumberedDocument" /> wrote for a name and count.
    /// </summary>
    /// <param name="document">The document to check.</param>
    /// <param name="name">The name of the array.</param>
    /// <param name="count">The number of tables in the array.</param>
    private static void AssertNumbered(TomlDocument document, string name, int count)
    {
        TomlElement root = document.RootElement;
        Assert.AreEqual(1, root.EnumerateObject().Count(), $"The document of {name} holds one array.");
        TomlElement array = root.GetProperty(name);
        Assert.AreEqual(count, array.GetArrayLength(), $"The length of {name}.");
        int i = 0;
        foreach (TomlElement table in array.EnumerateArray())
        {
            Assert.AreEqual((long)i, table.GetProperty("n").GetInt64(), $"{name}[{i}].n");
            Assert.AreEqual(name + i.ToString(CultureInfo.InvariantCulture), table.GetProperty("s").GetString(), $"{name}[{i}].s");
            Assert.AreEqual((long)(i * 2), table.GetProperty("eé").GetInt64(), $"{name}[{i}].eé");
            i++;
        }
    }
}
