// ---------------------------------------------------------------------------------------------------------------
// <copyright file="YamlDocumentTests.WriteTo.cs" company="Bodu Pty. Ltd.">
// Copyright (c) Bodu Pty. Ltd. All rights reserved.
// </copyright>
// ---------------------------------------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using Bodu.Text.Yaml.Document;
using Bodu.Text.Yaml.Reader;
using Bodu.Text.Yaml.Writer;

namespace Bodu.Text.Yaml;

/// <summary>
/// Verifies <see cref="YamlElement.WriteTo" />: every key and string is written as the writer writes the same text given
/// as a string, which the node tree and the serializer give it, at every nesting a key can stand before.
/// </summary>
public partial class YamlDocumentTests
{
    /// <summary>The characters the seeded texts are drawn from: those that decide how a scalar is written, and a few that do not.</summary>
    private const string SeededTextAlphabet = "0123456789...+-_eExXaAnNyYtToOfFlLsSuUrR~<: #'\"\\,[]{}&*!|>%@`? \u00e9\u4e2d\u0085\n\t";

    /// <summary>
    /// Verifies that a document of mappings under mappings, in sequences and empty ones, each of whose keys waits for
    /// the line its container begins on, is written back exactly as it stands.
    /// </summary>
    /// <param name="testName">The name of the case.</param>
    /// <param name="yaml">The document, in the form the writer writes.</param>
    [TestMethod]
    [DataRow("one level", "a: 1\nb: x\n")]
    [DataRow("mapping under mapping under mapping", "a:\n  b:\n    c: 1\n")]
    [DataRow("longer outer keys than inner ones", "outermost:\n  outer:\n    in: 1\n  o2:\n    i: x\n")]
    [DataRow("longer inner keys than outer ones", "a:\n  inner:\n    innermost: 1\nb:\n  c: 2\n")]
    [DataRow("empty containers as values", "a: {}\nb:\n  c: []\n  d: {}\ne: x\n")]
    [DataRow("empty mapping as the last value", "a:\n  b:\n    c: {}\n")]
    [DataRow("sequence under a key", "a:\n  - 1\n  - x\nb: z\n")]
    [DataRow("sequence of mappings under a key", "a:\n  -\n    b: 1\n    c:\n      d: x\n  -\n    b: {}\ne: 2\n")]
    [DataRow("sequence of sequences under a key", "a:\n  -\n    - 1\n    - []\n  -\n    -\n      b: x\n")]
    [DataRow("mapping at the root of a sequence", "-\n  a:\n    b: 1\n-\n  a:\n    b: 2\n")]
    public void WriteTo_WhenContainersAreNested_ShouldWriteEachKeyBeforeItsOwnValue(string testName, string yaml)
    {
        using var document = YamlDocument.Parse(yaml);

        Assert.AreEqual(yaml, WriteToText(document.RootElement), testName);
    }

    /// <summary>
    /// Verifies that a text is written as the writer writes the same text given as a string, as a key, as a value and as
    /// a sequence item, whether it is written plain or must be quoted.
    /// </summary>
    /// <param name="text">The text.</param>
    [TestMethod]
    [DataRow("plain")]
    [DataRow("two words")]
    [DataRow("")]
    [DataRow(" pad ")]
    [DataRow("trailing ")]
    [DataRow("true")]
    [DataRow("No")]
    [DataRow("y")]
    [DataRow("nullable")]
    [DataRow("null")]
    [DataRow("~")]
    [DataRow("~a")]
    [DataRow("123")]
    [DataRow("019")]
    [DataRow("0x1F")]
    [DataRow("1.2")]
    [DataRow("1.2.3")]
    [DataRow("10.0.0.1")]
    [DataRow("2026-01-01T00:00:00Z")]
    [DataRow(".inf")]
    [DataRow("1:30")]
    [DataRow("<<")]
    [DataRow("a: b")]
    [DataRow("a:b")]
    [DataRow("x:")]
    [DataRow("https://example.com/a#b")]
    [DataRow("a #b")]
    [DataRow("# c")]
    [DataRow("-x")]
    [DataRow("---")]
    [DataRow("...")]
    [DataRow("... n")]
    [DataRow("line\nbreak")]
    [DataRow("tab\there")]
    [DataRow("quote\"s")]
    [DataRow("back\\slash")]
    [DataRow("caf\u00e9")]
    [DataRow("\U0001F600")]
    [DataRow("\u0085")]
    [DataRow("!tag")]
    [DataRow("'single'")]
    [DataRow("[a]")]
    public void WriteTo_WhenTextIsAKeyAndAValue_ShouldWriteItAsAStringIsWritten(string text)
    {
        string expected = YamlSerializer.Serialize(new List<Dictionary<string, List<string>>>
        {
            new() { [text] = [text, text], ["after"] = [text] },
        });
        using var document = YamlDocument.Parse(expected);

        Assert.AreEqual(expected, WriteToText(document.RootElement));
    }

    /// <summary>
    /// Verifies that seeded texts, drawn from the characters that decide how a scalar is written, are each written as
    /// the writer writes the same text given as a string, as keys and as sequence items.
    /// </summary>
    [TestMethod]
    [TestCategory("Regression")]
    public void WriteTo_WhenTextsAreSeeded_ShouldWriteEachAsAStringIsWritten()
    {
        var random = new Random(20270102);
        for (int round = 0; round < 1_000; round++)
        {
            List<string> texts = Enumerable.Range(0, 30).Select(_ => CreateSeededText(random)).ToList();
            string items = YamlSerializer.Serialize(texts);
            string entries = YamlSerializer.Serialize(texts.Distinct(StringComparer.Ordinal).ToDictionary(text => text, text => text, StringComparer.Ordinal));
            using var itemsDocument = YamlDocument.Parse(items);
            using var entriesDocument = YamlDocument.Parse(entries);

            Assert.AreEqual(items, WriteToText(itemsDocument.RootElement), $"The sequence of round {round}.");
            Assert.AreEqual(entries, WriteToText(entriesDocument.RootElement), $"The mapping of round {round}.");
        }
    }

    /// <summary>
    /// Verifies that a key at, and past, the length an implicit key may have is written as the writer writes it given as
    /// a string: on the value's line, or as an explicit key on a line of its own.
    /// </summary>
    /// <param name="character">The character the key repeats.</param>
    /// <param name="length">The number of characters in the key.</param>
    [TestMethod]
    [DataRow("k", 1_023)]
    [DataRow("k", 1_024)]
    [DataRow("k", 1_025)]
    [DataRow("k", 5_000)]
    [DataRow("\u00e9", 1_024)]
    [DataRow("\u00e9", 1_025)]
    public void WriteTo_WhenKeyIsLong_ShouldWriteItAsAStringIsWritten(string character, int length)
    {
        string key = string.Concat(Enumerable.Repeat(character, length));
        string expected = YamlSerializer.Serialize(new Dictionary<string, object> { [key] = new Dictionary<string, string> { [key] = "x" }, ["b"] = 1 });
        using var document = YamlDocument.Parse(expected);

        Assert.AreEqual(expected, WriteToText(document.RootElement));
    }

    /// <summary>
    /// Verifies that an element written under a key its caller wrote, among the caller's own entries, leaves the caller's
    /// keys and its own each before their own value.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenCallerWritesItsOwnKeys_ShouldKeepEachKeyBeforeItsValue()
    {
        using var document = YamlDocument.Parse("a:\n  b: 1\nc: {}\n");
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new Utf8YamlWriter(buffer);

        writer.WriteStartMapping();
        writer.WritePropertyName("first");
        document.RootElement.WriteTo(writer);
        writer.WritePropertyName("second");
        document.RootElement.GetProperty("c").WriteTo(writer);
        writer.WritePropertyName("third");
        document.RootElement.GetProperty("a").GetProperty("b").WriteTo(writer);
        writer.WriteEndMapping();

        Assert.AreEqual("first:\n  a:\n    b: 1\n  c: {}\nsecond: {}\nthird: 1\n", Encoding.UTF8.GetString(buffer.WrittenSpan));
    }

    /// <summary>
    /// Verifies that writing an element after the document's root value has been written throws
    /// <see cref="InvalidOperationException" />.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenRootIsAlreadyWritten_ShouldThrowInvalidOperationException()
    {
        using var document = YamlDocument.Parse("a: 1\n");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            var writer = new Utf8YamlWriter(new ArrayBufferWriter<byte>());
            document.RootElement.WriteTo(writer);
            document.RootElement.WriteTo(writer);
        });
    }

    /// <summary>
    /// Verifies that a document whose aliases and merge keys repeat a mapping writes the composed tree, each key before
    /// its own value.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenMappingIsAliasedAndMerged_ShouldWriteTheComposedTree()
    {
        using var document = YamlDocument.Parse(
            "base: &b\n  x: 1\n  v: {z: 10.0.0.1}\nalias: *b\nmerged:\n  <<: *b\n  w: 2\n",
            new YamlDocumentOptions { MergeKeyBehavior = YamlMergeKeyBehavior.Expand });

        Assert.AreEqual(
            "base:\n  x: 1\n  v:\n    z: 10.0.0.1\nalias:\n  x: 1\n  v:\n    z: 10.0.0.1\nmerged:\n  w: 2\n  x: 1\n  v:\n    z: 10.0.0.1\n",
            WriteToText(document.RootElement));
    }

    /// <summary>
    /// Verifies that <see cref="YamlElement.WriteTo" /> throws <see cref="ObjectDisposedException" /> once the document
    /// has been disposed.
    /// </summary>
    [TestMethod]
    public void WriteTo_WhenDocumentDisposed_ShouldThrowObjectDisposedException()
    {
        var document = YamlDocument.Parse("a: 1\n");
        YamlElement element = document.RootElement;
        document.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() =>
        {
            _ = WriteToText(element);
        });
    }

    /// <summary>
    /// Writes an element to a new destination.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The text written.</returns>
    private static string WriteToText(YamlElement element)
    {
        var buffer = new ArrayBufferWriter<byte>();
        element.WriteTo(new Utf8YamlWriter(buffer));
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Creates a text of up to ten seeded characters.
    /// </summary>
    /// <param name="random">The seeded source.</param>
    /// <returns>The text, which may be empty.</returns>
    private static string CreateSeededText(Random random)
    {
        var text = new StringBuilder();
        for (int remaining = random.Next(0, 11); remaining > 0; remaining--)
            text.Append(SeededTextAlphabet[random.Next(SeededTextAlphabet.Length)]);

        return text.ToString();
    }
}
