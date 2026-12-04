// ---------------------------------------------------------------------------------------------------------------
// <copyright file="TomlDocumentTests.Keys.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using Bodu.Text.Toml.Document;

namespace Bodu.Text.Toml;

/// <summary>
/// Verifies how a parsed <see cref="TomlDocument" /> holds its keys: undecoded until a name is asked for, looked up by
/// the UTF-8 bytes of the name asked for, decoded once per row into one string per distinct key, and released with the
/// document, on one thread or many.
/// </summary>
public partial class TomlDocumentTests
{
    /// <summary>
    /// Verifies that parsing a document decodes none of its keys: the parse of a document of thousands of distinct keys,
    /// which would allocate a string for each key it decoded, allocates less than one string per hundred keys.
    /// </summary>
    [TestMethod]
    public void Parse_WhenTheDocumentHasManyDistinctKeys_ShouldDecodeNone()
    {
        byte[] utf8Toml = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 4000).Select(i => string.Create(CultureInfo.InvariantCulture, $"key{i:D5} = {i}\n"))));

        long allocated = MeasureParse(utf8Toml);

        Assert.IsTrue(allocated < 40 * 32, string.Create(CultureInfo.InvariantCulture, $"{allocated} B"));
    }

    /// <summary>
    /// Verifies that a property name is decoded the first time it is asked for, and that the rows a key names, in the
    /// same table across enumerations or in different tables, share one string.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenNamesAreReadAgain_ShouldReturnOneStringPerKey()
    {
        using TomlDocument document = TomlDocument.Parse("[a]\nname = 1\n[b]\nname = 2\n"u8);
        TomlElement root = document.RootElement;

        string first = root.GetProperty("a").EnumerateObject().First().Name;
        string again = root.GetProperty("a").EnumerateObject().First().Name;
        string other = root.GetProperty("b").EnumerateObject().First().Name;

        Assert.AreEqual("name", first);
        Assert.AreSame(first, again);
        Assert.AreSame(first, other);
    }

    /// <summary>
    /// Verifies that a lookup by name finds a key however it is spelled - bare, quoted, with escapes, or holding
    /// characters of every UTF-8 length - in a small table and in one the builder indexes, and finds nothing for a name
    /// that differs from every key, by case or by a byte, or that holds an unpaired surrogate.
    /// </summary>
    /// <param name="members">The number of members the table has beside the keys looked up.</param>
    [TestMethod]
    [DataRow(0, DisplayName = "small table")]
    [DataRow(40, DisplayName = "indexed table")]
    public void TryGetProperty_WhenLookedUpByName_ShouldCompareTheNamesText(int members)
    {
        var toml = new StringBuilder();
        toml.Append("bare = 1\n\"quoted key\" = 2\n\"esc\\u00e9\\tz\" = 3\n'lit\u00e9' = 4\n\"\u20ac\U0001D11E\" = 5\n\"\\uFFFD\" = 6\n");
        for (int i = 0; i < members; i++)
            toml.Append(CultureInfo.InvariantCulture, $"m{i} = {i}\n");

        using TomlDocument document = TomlDocument.Parse(Encoding.UTF8.GetBytes(toml.ToString()));
        TomlElement root = document.RootElement;

        Assert.AreEqual(1L, root.GetProperty("bare").GetInt64());
        Assert.AreEqual(2L, root.GetProperty("quoted key").GetInt64());
        Assert.AreEqual(3L, root.GetProperty("escé\tz").GetInt64());
        Assert.AreEqual(4L, root.GetProperty("lité").GetInt64());
        Assert.AreEqual(5L, root.GetProperty("€\U0001D11E").GetInt64());
        Assert.AreEqual(6L, root.GetProperty("�").GetInt64());
        foreach (string missing in (string[])["Bare", "bar", "bare ", "escé\tZ", "esc\\u00e9\\tz", "litÉ", "€", "\uD834", "bare\uD800", string.Empty])
            Assert.IsFalse(root.TryGetProperty(missing, out _), missing);

        string[] names = [.. root.EnumerateObject().Select(property => property.Name)];
        Assert.AreEqual("escé\tz", names[2]);
        Assert.AreEqual("€\U0001D11E", names[4]);
    }

    /// <summary>
    /// Verifies that a name longer than the longest one encoded for a byte comparison is still found by comparing it
    /// with the keys' text.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void TryGetProperty_WhenTheNameIsLongerThanTheEncodedLimit_ShouldCompareTheText()
    {
        string name = new('k', (1 << 20) + 1);
        using TomlDocument document = TomlDocument.Parse(Encoding.UTF8.GetBytes($"{name} = 1\nother = 2\n"));

        Assert.IsTrue(document.RootElement.TryGetProperty(name, out TomlElement value));
        Assert.AreEqual(1L, value.GetInt64());
        Assert.IsFalse(document.RootElement.TryGetProperty(name + "k", out _));
    }

    /// <summary>
    /// Verifies that a property taken before the document is disposed keeps its name, that a name asked for after the
    /// disposal throws <see cref="ObjectDisposedException" />, and that disposing twice after names were decoded has no
    /// further effect.
    /// </summary>
    [TestMethod]
    public void Dispose_WhenNamesWereDecoded_ShouldReleaseThemWithTheDocument()
    {
        TomlDocument document = TomlDocument.Parse("a = 1\nb = 2\n"u8);
        TomlProperty taken = document.RootElement.EnumerateObject().First();
        TomlElement root = document.RootElement;

        document.Dispose();
        document.Dispose();

        Assert.AreEqual("a", taken.Name);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = root.EnumerateObject().First().Name;
        });
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = root.TryGetProperty("b", out _);
        });

        using TomlDocument next = TomlDocument.Parse("c = 3\n"u8);
        Assert.AreEqual("c", next.RootElement.EnumerateObject().Single().Name);
    }

    /// <summary>
    /// Verifies that many threads reading the names of one document at once, the first readers of each row among them,
    /// all read every name, and the same string for each key.
    /// </summary>
    [TestMethod]
    public void EnumerateObject_WhenManyThreadsReadTheNamesAtOnce_ShouldGiveEachTheSameNames()
    {
        const int Tables = 200;
        var toml = new StringBuilder();
        for (int i = 0; i < Tables; i++)
            toml.Append(CultureInfo.InvariantCulture, $"[t{i}]\nshared = {i}\nown{i} = {i}\n");

        using TomlDocument document = TomlDocument.Parse(Encoding.UTF8.GetBytes(toml.ToString()));
        TomlElement root = document.RootElement;
        string[][] seen = new string[8][];
        using var start = new Barrier(seen.Length);

        Thread[] threads = [.. Enumerable.Range(0, seen.Length).Select(worker => new Thread(() =>
        {
            start.SignalAndWait();
            seen[worker] = [.. root.EnumerateObject().SelectMany(table => table.Value.EnumerateObject().Select(property => property.Name))];
        }))];

        foreach (Thread thread in threads)
            thread.Start();

        foreach (Thread thread in threads)
            thread.Join();

        string[] expected = [.. Enumerable.Range(0, Tables).SelectMany(i => new[] { "shared", string.Create(CultureInfo.InvariantCulture, $"own{i}") })];
        foreach (string[] names in seen)
        {
            CollectionAssert.AreEqual(expected, names);
            for (int i = 0; i < names.Length; i++)
                Assert.AreSame(seen[0][i], names[i]);
        }

        Assert.IsTrue(seen[0].Where(name => name == "shared").All(name => ReferenceEquals(name, seen[0][0])));
    }

    /// <summary>
    /// Measures the bytes one parse of a document allocates once it is disposed, after a first parse has absorbed the
    /// one-time costs.
    /// </summary>
    /// <param name="utf8Toml">The document.</param>
    /// <returns>The bytes the second parse allocated on the current thread.</returns>
    private static long MeasureParse(byte[] utf8Toml)
    {
        TomlDocument.Parse(utf8Toml).Dispose();
        long before = GC.GetAllocatedBytesForCurrentThread();
        TomlDocument.Parse(utf8Toml).Dispose();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
